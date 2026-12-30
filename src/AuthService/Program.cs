using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AuthService;
using AuthService.Data;
using AuthService.Domain;
using AuthService.Services;
using AuthService.Workers;
using BuildingBlocks.Correlation;
using BuildingBlocks.Events;
using BuildingBlocks.Messaging;
using BuildingBlocks.Outbox;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AuthDbContext>(opt =>
    opt.UseSqlServer(builder.Configuration.GetConnectionString("Default")));

builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection("RabbitMq"));
builder.Services.Configure<GoogleAuthOptions>(builder.Configuration.GetSection("GoogleAuth"));
builder.Services.Configure<PhoneOtpOptions>(builder.Configuration.GetSection("PhoneOtp"));
builder.Services.Configure<RegistrationVerificationOptions>(builder.Configuration.GetSection("RegistrationVerification"));
builder.Services.Configure<FirebaseAuthOptions>(builder.Configuration.GetSection("Firebase"));
builder.Services.Configure<InternalApiOptions>(builder.Configuration.GetSection("InternalApi"));
builder.Services.AddSingleton<IEventBus, RabbitMqEventBus>();
builder.Services.AddHostedService<AuthOutboxPublisher>();
builder.Services.AddHttpClient<GoogleIdentityVerifier>();
builder.Services.AddHttpClient<TwilioVerifyClient>();
builder.Services.AddSingleton<FirebaseIdentityVerifier>();

var jwtOptions = builder.Configuration.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
if (jwtOptions.Secret.Length < 32) throw new InvalidOperationException("Jwt:Secret must contain at least 32 characters.");
builder.Services.AddSingleton(jwtOptions);

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(opt =>
    {
        opt.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ClockSkew = TimeSpan.FromSeconds(15),
            ValidIssuer = jwtOptions.Issuer,
            ValidAudience = jwtOptions.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.Secret))
        };
        opt.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var idText = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                var versionText = context.Principal?.FindFirstValue("token_version");
                if (!Guid.TryParse(idText, out var userId) || !int.TryParse(versionText, out var tokenVersion))
                {
                    context.Fail("Token payload is invalid.");
                    return;
                }
                var db = context.HttpContext.RequestServices.GetRequiredService<AuthDbContext>();
                var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == userId, context.HttpContext.RequestAborted);
                if (user is null || !user.IsActive || user.TokenVersion != tokenVersion)
                    context.Fail("Token has been revoked.");
            }
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdminOnly", policy => policy.RequireRole("Admin"));
});
builder.Services.AddHealthChecks().AddDbContextCheck<AuthDbContext>();

var app = builder.Build();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
    await db.Database.EnsureCreatedAsync();

    await SeedUser(
        db,
        Guid.Parse("11111111-1111-1111-1111-111111111111"),
        builder.Configuration["SeedAdmin:Name"] ?? "Quản trị viên",
        builder.Configuration["SeedAdmin:Email"] ?? "admin@bienso.vn",
        builder.Configuration["SeedAdmin:Password"] ?? "Admin@123456",
        "Admin",
        builder.Configuration["SeedAdmin:Phone"] ?? "+84900000001",
        phoneVerified: true);

    await SeedUser(
        db,
        Guid.Parse("22222222-2222-2222-2222-222222222222"),
        builder.Configuration["SeedBidder:Name"] ?? "Người đấu giá demo",
        builder.Configuration["SeedBidder:Email"] ?? "bidder1@bienso.vn",
        builder.Configuration["SeedBidder:Password"] ?? "Bidder@123456",
        "Bidder",
        builder.Configuration["SeedBidder:Phone"] ?? "+84900000002",
        phoneVerified: true);
}

app.MapGet("/auth/config", (GoogleIdentityVerifier google, FirebaseIdentityVerifier firebase, IOptions<PhoneOtpOptions> phoneOptions, IHostEnvironment env) =>
{
    var phone = phoneOptions.Value;
    return Results.Ok(new
    {
        firebase = firebase.PublicConfiguration,
        googleEnabled = google.Enabled,
        googleClientId = google.ClientId,
        phoneOtpEnabled = phone.Enabled,
        phoneOtpMode = phone.Mode,
        demoOtpVisible = CanExposeDemoCodes(env) && phone.Enabled && string.Equals(phone.Mode, "Mock", StringComparison.OrdinalIgnoreCase) && phone.ExposeDemoCode
    });
});

app.MapPost("/auth/registration/start", async (
    StartRegistrationRequest req,
    AuthDbContext db,
    JwtOptions jwt,
    IOptions<RegistrationVerificationOptions> verificationAccessor,
    IOptions<PhoneOtpOptions> phoneAccessor,
    TwilioVerifyClient twilio,
    FirebaseIdentityVerifier firebase,
    IHostEnvironment env,
    HttpContext http,
    CancellationToken ct) =>
{
    var verification = verificationAccessor.Value;
    var phoneOptions = phoneAccessor.Value;
    var fullName = (req.FullName ?? string.Empty).Trim();
    var email = NormalizeEmail(req.Email);
    var phone = NormalizeVietnamPhone(req.PhoneNumber);
    var provider = string.Equals(req.PhoneProvider, "Firebase", StringComparison.OrdinalIgnoreCase) ? "Firebase" : "Server";

    if (!req.AcceptedTerms) return Results.BadRequest(new { code = "TermsRequired", message = "Bạn cần đồng ý điều khoản sử dụng và chính sách bảo mật." });
    if (fullName.Length < 2) return Results.BadRequest(new { code = "InvalidFullName", message = "Họ tên phải có ít nhất 2 ký tự." });
    if (!IsValidEmail(email)) return Results.BadRequest(new { code = "InvalidEmail", message = "Email không hợp lệ." });
    if (phone is null) return Results.BadRequest(new { code = "InvalidPhone", message = "Số điện thoại không hợp lệ. Ví dụ: 0901234567." });
    if (!IsStrongPassword(req.Password)) return Results.BadRequest(new { code = "WeakPassword", message = "Mật khẩu cần ít nhất 8 ký tự, gồm chữ hoa, chữ thường, số và ký tự đặc biệt." });
    if (provider == "Firebase" && !firebase.Enabled) return Results.Json(new { code = "FirebaseNotConfigured", message = "Firebase Phone Auth chưa được cấu hình." }, statusCode: StatusCodes.Status503ServiceUnavailable);
    if (provider == "Server" && !phoneOptions.Enabled) return Results.Json(new { code = "PhoneOtpDisabled", message = "Server OTP đang tắt. Hãy bật Firebase Phone Auth hoặc kiểm tra cấu hình /auth/config." }, statusCode: StatusCodes.Status503ServiceUnavailable);
    if (await db.Users.AnyAsync(x => x.Email == email, ct)) return Results.Conflict(new { code = "EmailExists", message = "Email đã được sử dụng." });
    if (await db.Users.AnyAsync(x => x.PhoneNumber == phone, ct)) return Results.Conflict(new { code = "PhoneExists", message = "Số điện thoại đã được sử dụng." });

    var recent = await db.PendingRegistrations
        .Where(x => (x.Email == email || x.PhoneNumber == phone) && x.CompletedAt == null)
        .OrderByDescending(x => x.CreatedAt)
        .FirstOrDefaultAsync(ct);
    if (recent is not null && recent.CreatedAt > DateTimeOffset.UtcNow.AddSeconds(-verification.ResendCooldownSeconds))
        return Results.Json(new { code = "RegistrationTooFrequent", message = $"Vui lòng chờ {verification.ResendCooldownSeconds} giây trước khi yêu cầu lại." }, statusCode: StatusCodes.Status429TooManyRequests);

    var emailCode = GenerateOtp();
    var phoneCode = provider == "Server" && !string.Equals(phoneOptions.Mode, "Twilio", StringComparison.OrdinalIgnoreCase) ? GenerateOtp() : null;
    var expiresAt = DateTimeOffset.UtcNow.AddMinutes(Math.Clamp(verification.ExpirationMinutes, 3, 30));

    if (provider == "Server" && string.Equals(phoneOptions.Mode, "Twilio", StringComparison.OrdinalIgnoreCase))
    {
        if (!twilio.Enabled) return Results.Json(new { code = "TwilioNotConfigured", message = "Twilio Verify chưa được cấu hình đầy đủ." }, statusCode: StatusCodes.Status503ServiceUnavailable);
        if (!await twilio.SendAsync(phone, ct)) return Results.Json(new { code = "OtpSendFailed", message = "Không gửi được OTP SMS." }, statusCode: StatusCodes.Status502BadGateway);
    }

    var pending = new PendingRegistration
    {
        FullName = fullName,
        Email = email,
        PhoneNumber = phone,
        PasswordHash = HashPassword(req.Password),
        EmailCodeHash = HashOtp(email, emailCode, jwt.Secret),
        PhoneCodeHash = phoneCode is null ? null : HashOtp(phone, phoneCode, jwt.Secret),
        PhoneProvider = provider,
        ExpiresAt = expiresAt
    };
    db.PendingRegistrations.Add(pending);
    AddRegistrationEmailOtpOutbox(db, pending, emailCode, GetCorrelationId(http));
    await db.SaveChangesAsync(ct);

    var exposeCodes = CanExposeDemoCodes(env) && verification.ExposeDemoCodes && phoneOptions.ExposeDemoCode;
    return Results.Ok(new
    {
        registrationId = pending.PendingRegistrationId,
        expiresInSeconds = (int)Math.Max(1, (expiresAt - DateTimeOffset.UtcNow).TotalSeconds),
        resendCooldownSeconds = verification.ResendCooldownSeconds,
        emailMasked = MaskEmail(email),
        phoneMasked = MaskPhone(phone),
        phoneProvider = provider,
        demoEmailCode = (string?)null,
        demoPhoneCode = exposeCodes ? phoneCode : null
    });
});

app.MapPost("/auth/registration/verify", async (
    VerifyRegistrationRequest req,
    AuthDbContext db,
    JwtOptions jwt,
    IOptions<RegistrationVerificationOptions> verificationAccessor,
    IOptions<PhoneOtpOptions> phoneAccessor,
    TwilioVerifyClient twilio,
    FirebaseIdentityVerifier firebase,
    HttpContext http,
    CancellationToken ct) =>
{
    var pending = await db.PendingRegistrations.SingleOrDefaultAsync(x => x.PendingRegistrationId == req.RegistrationId, ct);
    if (pending is null || pending.CompletedAt.HasValue) return Results.NotFound(new { code = "RegistrationNotFound", message = "Yêu cầu đăng ký không còn tồn tại." });
    if (pending.ExpiresAt <= DateTimeOffset.UtcNow) return Results.Json(new { code = "RegistrationExpired", message = "Mã xác thực đã hết hạn. Vui lòng đăng ký lại." }, statusCode: StatusCodes.Status410Gone);

    var maxAttempts = Math.Clamp(verificationAccessor.Value.MaxAttempts, 3, 10);
    if (pending.EmailAttempts >= maxAttempts || pending.PhoneAttempts >= maxAttempts)
        return Results.Json(new { code = "TooManyAttempts", message = "Bạn đã nhập sai quá nhiều lần. Vui lòng đăng ký lại." }, statusCode: StatusCodes.Status429TooManyRequests);

    if (!pending.EmailVerified)
    {
        pending.EmailAttempts++;
        pending.EmailVerified = SecureHashEquals(pending.EmailCodeHash, HashOtp(pending.Email, req.EmailCode?.Trim() ?? string.Empty, jwt.Secret));
    }

    var phoneVerified = pending.PhoneVerified;
    if (!phoneVerified && pending.PhoneProvider == "Firebase")
    {
        pending.PhoneAttempts++;
        var identity = await firebase.VerifyAsync(req.FirebasePhoneIdToken ?? string.Empty, ct);
        phoneVerified = identity is not null && identity.PhoneVerified && string.Equals(identity.PhoneNumber, pending.PhoneNumber, StringComparison.Ordinal);
    }
    else if (!phoneVerified && string.Equals(phoneAccessor.Value.Mode, "Twilio", StringComparison.OrdinalIgnoreCase))
    {
        pending.PhoneAttempts++;
        phoneVerified = await twilio.VerifyAsync(pending.PhoneNumber, req.PhoneCode?.Trim() ?? string.Empty, ct);
    }
    else if (!phoneVerified)
    {
        pending.PhoneAttempts++;
        phoneVerified = pending.PhoneCodeHash is not null && SecureHashEquals(pending.PhoneCodeHash, HashOtp(pending.PhoneNumber, req.PhoneCode?.Trim() ?? string.Empty, jwt.Secret));
    }
    pending.PhoneVerified = phoneVerified;

    if (!pending.EmailVerified || !pending.PhoneVerified)
    {
        await db.SaveChangesAsync(ct);
        return Results.Json(new
        {
            code = "VerificationIncomplete",
            message = !pending.EmailVerified && !pending.PhoneVerified ? "Cả hai mã xác thực chưa chính xác." : !pending.EmailVerified ? "Mã OTP email chưa chính xác." : "Mã OTP số điện thoại chưa chính xác.",
            emailVerified = pending.EmailVerified,
            phoneVerified = pending.PhoneVerified,
            remainingAttempts = Math.Max(0, maxAttempts - Math.Max(pending.EmailAttempts, pending.PhoneAttempts))
        }, statusCode: StatusCodes.Status401Unauthorized);
    }

    if (await db.Users.AnyAsync(x => x.Email == pending.Email || x.PhoneNumber == pending.PhoneNumber, ct))
        return Results.Conflict(new { code = "AccountExists", message = "Email hoặc số điện thoại đã thuộc một tài khoản khác." });

    var user = new AppUser
    {
        FullName = pending.FullName,
        Email = pending.Email,
        PhoneNumber = pending.PhoneNumber,
        PasswordHash = pending.PasswordHash,
        Role = "Bidder",
        CreatedMethod = "VerifiedLocal",
        EmailVerified = true,
        PhoneVerified = true,
        LastLoginAt = DateTimeOffset.UtcNow
    };
    db.Users.Add(user);
    pending.CompletedAt = DateTimeOffset.UtcNow;
    AddUserRegisteredOutbox(db, user, "VerifiedLocal", GetCorrelationId(http));
    await db.SaveChangesAsync(ct);
    return Results.Created($"/auth/users/{user.UserId}", ToAuthResponse(user, jwt, "VerifiedLocal"));
});

app.MapPost("/auth/registration/{registrationId:guid}/resend", async (
    Guid registrationId,
    ResendRegistrationOtpRequest req,
    AuthDbContext db,
    JwtOptions jwt,
    IOptions<RegistrationVerificationOptions> verificationAccessor,
    IOptions<PhoneOtpOptions> phoneAccessor,
    TwilioVerifyClient twilio,
    IHostEnvironment env,
    HttpContext http,
    CancellationToken ct) =>
{
    var pending = await db.PendingRegistrations.SingleOrDefaultAsync(x => x.PendingRegistrationId == registrationId && x.CompletedAt == null, ct);
    if (pending is null) return Results.NotFound(new { code = "RegistrationNotFound", message = "Yêu cầu đăng ký không tồn tại." });
    var verification = verificationAccessor.Value;
    var channel = (req.Channel ?? string.Empty).Trim().ToLowerInvariant();
    if (channel is not ("email" or "phone")) return Results.BadRequest(new { code = "InvalidChannel", message = "Kênh gửi lại phải là email hoặc phone." });

    var lastSent = channel == "email" ? pending.LastEmailSentAt : pending.LastPhoneSentAt;
    var wait = verification.ResendCooldownSeconds - (int)(DateTimeOffset.UtcNow - lastSent).TotalSeconds;
    if (wait > 0) return Results.Json(new { code = "OtpTooFrequent", message = $"Vui lòng chờ {wait} giây.", retryAfterSeconds = wait }, statusCode: StatusCodes.Status429TooManyRequests);

    string? demoCode = null;
    if (channel == "email")
    {
        var code = GenerateOtp();
        pending.EmailCodeHash = HashOtp(pending.Email, code, jwt.Secret);
        pending.EmailAttempts = 0;
        pending.EmailVerified = false;
        pending.EmailResendCount++;
        pending.LastEmailSentAt = DateTimeOffset.UtcNow;
        AddRegistrationEmailOtpOutbox(db, pending, code, GetCorrelationId(http));
        demoCode = null;
    }
    else
    {
        if (pending.PhoneProvider == "Firebase")
            return Results.Ok(new { sent = false, clientActionRequired = true, message = "Firebase sẽ gửi lại OTP trực tiếp từ trình duyệt." });

        if (string.Equals(phoneAccessor.Value.Mode, "Twilio", StringComparison.OrdinalIgnoreCase))
        {
            if (!await twilio.SendAsync(pending.PhoneNumber, ct)) return Results.Json(new { code = "OtpSendFailed", message = "Không gửi được OTP SMS." }, statusCode: StatusCodes.Status502BadGateway);
        }
        else
        {
            var code = GenerateOtp();
            pending.PhoneCodeHash = HashOtp(pending.PhoneNumber, code, jwt.Secret);
            demoCode = CanExposeDemoCodes(env) && phoneAccessor.Value.ExposeDemoCode ? code : null;
        }
        pending.PhoneAttempts = 0;
        pending.PhoneVerified = false;
        pending.PhoneResendCount++;
        pending.LastPhoneSentAt = DateTimeOffset.UtcNow;
    }
    pending.ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(Math.Clamp(verification.ExpirationMinutes, 3, 30));
    await db.SaveChangesAsync(ct);
    return Results.Ok(new { sent = true, channel, expiresInSeconds = verification.ExpirationMinutes * 60, demoCode });
});

app.MapPost("/auth/password/forgot", async (ForgotPasswordRequest req, AuthDbContext db, JwtOptions jwt, IOptions<RegistrationVerificationOptions> verificationAccessor, IHostEnvironment env, HttpContext http, CancellationToken ct) =>
{
    var email = NormalizeEmail(req.Email);
    if (!IsValidEmail(email)) return Results.BadRequest(new { code = "InvalidEmail", message = "Email không hợp lệ." });
    var user = await db.Users.SingleOrDefaultAsync(x => x.Email == email && x.IsActive, ct);
    if (user is null) return Results.Ok(new { accepted = true, message = "Nếu email tồn tại, mã đặt lại mật khẩu sẽ được gửi." });

    var recent = await db.PasswordResetChallenges.Where(x => x.UserId == user.UserId && !x.IsUsed).OrderByDescending(x => x.CreatedAt).FirstOrDefaultAsync(ct);
    if (recent is not null && recent.CreatedAt > DateTimeOffset.UtcNow.AddSeconds(-45))
        return Results.Json(new { code = "TooFrequent", message = "Vui lòng chờ trước khi yêu cầu lại." }, statusCode: StatusCodes.Status429TooManyRequests);

    var code = GenerateOtp();
    var challenge = new PasswordResetChallenge
    {
        UserId = user.UserId,
        Email = email,
        CodeHash = HashOtp(email, code, jwt.Secret),
        ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(10)
    };
    db.PasswordResetChallenges.Add(challenge);
    AddPasswordResetOtpOutbox(db, challenge, user, code, GetCorrelationId(http));
    await db.SaveChangesAsync(ct);
    return Results.Ok(new
    {
        accepted = true,
        challengeId = challenge.PasswordResetChallengeId,
        emailMasked = MaskEmail(email),
        expiresInSeconds = 600,
        demoCode = CanExposeDemoCodes(env) && verificationAccessor.Value.ExposeDemoCodes ? code : null
    });
});

app.MapPost("/auth/password/reset", async (ResetPasswordRequest req, AuthDbContext db, JwtOptions jwt, CancellationToken ct) =>
{
    var challenge = await db.PasswordResetChallenges.SingleOrDefaultAsync(x => x.PasswordResetChallengeId == req.ChallengeId && !x.IsUsed, ct);
    if (challenge is null || challenge.ExpiresAt <= DateTimeOffset.UtcNow) return Results.Json(new { code = "ResetExpired", message = "Yêu cầu đặt lại mật khẩu không hợp lệ hoặc đã hết hạn." }, statusCode: StatusCodes.Status410Gone);
    if (challenge.Attempts >= 5) return Results.Json(new { code = "TooManyAttempts", message = "Bạn đã nhập sai quá nhiều lần." }, statusCode: StatusCodes.Status429TooManyRequests);
    challenge.Attempts++;
    if (!SecureHashEquals(challenge.CodeHash, HashOtp(challenge.Email, req.Code?.Trim() ?? string.Empty, jwt.Secret)))
    {
        await db.SaveChangesAsync(ct);
        return Results.Json(new { code = "InvalidResetCode", message = "Mã đặt lại mật khẩu không chính xác." }, statusCode: StatusCodes.Status401Unauthorized);
    }
    if (!IsStrongPassword(req.NewPassword)) return Results.BadRequest(new { code = "WeakPassword", message = "Mật khẩu mới chưa đủ mạnh." });
    var user = await db.Users.SingleOrDefaultAsync(x => x.UserId == challenge.UserId, ct);
    if (user is null) return Results.NotFound();
    user.PasswordHash = HashPassword(req.NewPassword);
    user.PasswordChangedAt = DateTimeOffset.UtcNow;
    user.TokenVersion++;
    user.FailedLoginCount = 0;
    user.LockedUntil = null;
    challenge.IsUsed = true;
    await db.SaveChangesAsync(ct);
    return Results.Ok(new { reset = true, message = "Mật khẩu đã được cập nhật. Vui lòng đăng nhập lại." });
});


app.MapPost("/auth/register", () => Results.Json(new
{
    code = "LegacyRegistrationDisabled",
    message = "Đăng ký trực tiếp đã được tắt. Hãy dùng /auth/registration/start và /auth/registration/verify để xác thực đồng thời email và số điện thoại."
}, statusCode: StatusCodes.Status410Gone));

app.MapPost("/auth/login", async (LoginRequest req, AuthDbContext db, JwtOptions jwt, HttpContext http) =>
{
    var email = NormalizeEmail(req.Email);
    var user = await db.Users.SingleOrDefaultAsync(x => x.Email == email);
    if (user is null || string.IsNullOrWhiteSpace(user.PasswordHash))
        return Results.Json(new { code = "InvalidCredentials", message = "Email hoặc mật khẩu không chính xác." }, statusCode: StatusCodes.Status401Unauthorized);
    if (!user.IsActive)
        return Results.Json(new { code = "AccountDisabled", message = "Tài khoản đã bị quản trị viên khóa." }, statusCode: StatusCodes.Status403Forbidden);
    if (user.LockedUntil.HasValue && user.LockedUntil > DateTimeOffset.UtcNow)
        return Results.Json(new { code = "AccountTemporarilyLocked", message = $"Tài khoản tạm khóa đến {user.LockedUntil:HH:mm dd/MM/yyyy}." }, statusCode: StatusCodes.Status423Locked);

    if (!VerifyPassword(req.Password, user.PasswordHash))
    {
        user.FailedLoginCount++;
        if (user.FailedLoginCount >= 5)
        {
            user.LockedUntil = DateTimeOffset.UtcNow.AddMinutes(10);
            user.FailedLoginCount = 0;
        }
        await db.SaveChangesAsync();
        return Results.Json(new { code = "InvalidCredentials", message = "Email hoặc mật khẩu không chính xác." }, statusCode: StatusCodes.Status401Unauthorized);
    }

    user.FailedLoginCount = 0;
    user.LockedUntil = null;
    user.LastLoginAt = DateTimeOffset.UtcNow;
    await db.SaveChangesAsync();
    return Results.Ok(ToAuthResponse(user, jwt, "Local"));
});

app.MapPost("/auth/firebase", async (FirebaseLoginRequest req, FirebaseIdentityVerifier verifier, AuthDbContext db, JwtOptions jwt, HttpContext http, CancellationToken ct) =>
{
    if (!verifier.Enabled)
        return Results.Json(new { code = "FirebaseNotConfigured", message = "Firebase Authentication chưa được cấu hình đầy đủ. Xem docs/FIREBASE_SETUP_FROM_ZERO.md." }, statusCode: StatusCodes.Status503ServiceUnavailable);

    var identity = await verifier.VerifyAsync(req.IdToken, ct);
    if (identity is null)
        return Results.Json(new { code = "InvalidFirebaseToken", message = "Firebase ID token không hợp lệ hoặc đã hết hạn." }, statusCode: StatusCodes.Status401Unauthorized);

    var requestedEmail = string.IsNullOrWhiteSpace(req.Email) ? null : NormalizeEmail(req.Email);
    if (requestedEmail is not null && !IsValidEmail(requestedEmail))
        return Results.BadRequest(new { code = "InvalidEmail", message = "Email nhận thông báo không hợp lệ." });

    var user = await db.Users.SingleOrDefaultAsync(x => x.FirebaseUid == identity.Uid, ct);

    // Link a verified Google email or a verified phone number to an existing local account.
    if (user is null && identity.EmailVerified && !string.IsNullOrWhiteSpace(identity.Email))
        user = await db.Users.SingleOrDefaultAsync(x => x.Email == identity.Email, ct);
    if (user is null && !string.IsNullOrWhiteSpace(identity.PhoneNumber))
        user = await db.Users.SingleOrDefaultAsync(x => x.PhoneNumber == identity.PhoneNumber, ct);

    var created = false;
    if (user is null)
    {
        var contactEmail = identity.Email ?? requestedEmail;
        if (contactEmail is not null && await db.Users.AnyAsync(x => x.Email == contactEmail, ct))
            return Results.Conflict(new { code = "EmailExists", message = "Email đã thuộc một tài khoản khác. Hãy đăng nhập tài khoản đó trước." });

        var fullName = identity.FullName;
        if (string.IsNullOrWhiteSpace(fullName)) fullName = string.IsNullOrWhiteSpace(req.FullName) ? null : req.FullName.Trim();
        if (string.IsNullOrWhiteSpace(fullName))
            fullName = !string.IsNullOrWhiteSpace(identity.PhoneNumber)
                ? $"Người dùng {identity.PhoneNumber[^4..]}"
                : identity.Email ?? "Người dùng BIỂN SỐ VN";

        user = new AppUser
        {
            FirebaseUid = identity.Uid,
            FullName = fullName,
            Email = contactEmail,
            PhoneNumber = identity.PhoneNumber,
            Role = "Bidder",
            CreatedMethod = identity.Provider,
            EmailVerified = identity.EmailVerified,
            PhoneVerified = identity.PhoneVerified,
            LastLoginAt = DateTimeOffset.UtcNow
        };
        db.Users.Add(user);
        created = true;
    }
    else
    {
        if (!user.IsActive)
            return Results.Json(new { code = "AccountDisabled", message = "Tài khoản đã bị khóa." }, statusCode: StatusCodes.Status403Forbidden);

        if (!string.IsNullOrWhiteSpace(user.FirebaseUid) && !string.Equals(user.FirebaseUid, identity.Uid, StringComparison.Ordinal))
            return Results.Conflict(new { code = "FirebaseAccountConflict", message = "Tài khoản nội bộ đã liên kết với một tài khoản Firebase khác." });

        user.FirebaseUid ??= identity.Uid;
        if (!string.IsNullOrWhiteSpace(identity.FullName)) user.FullName = identity.FullName;
        if (user.Email is null && identity.Email is not null) user.Email = identity.Email;
        if (user.Email is null && requestedEmail is not null)
        {
            if (await db.Users.AnyAsync(x => x.Email == requestedEmail && x.UserId != user.UserId, ct))
                return Results.Conflict(new { code = "EmailExists", message = "Email đã thuộc một tài khoản khác." });
            user.Email = requestedEmail;
        }
        if (user.PhoneNumber is null && identity.PhoneNumber is not null) user.PhoneNumber = identity.PhoneNumber;
        user.EmailVerified = user.EmailVerified || identity.EmailVerified;
        user.PhoneVerified = user.PhoneVerified || identity.PhoneVerified;
        user.LastLoginAt = DateTimeOffset.UtcNow;
    }

    if (created) AddUserRegisteredOutbox(db, user, identity.Provider, GetCorrelationId(http));
    await db.SaveChangesAsync(ct);
    return Results.Ok(ToAuthResponse(user, jwt, identity.Provider));
});

app.MapPost("/auth/google", async (GoogleLoginRequest req, GoogleIdentityVerifier verifier, AuthDbContext db, JwtOptions jwt, HttpContext http, CancellationToken ct) =>
{
    if (!verifier.Enabled)
        return Results.Json(new { code = "GoogleNotConfigured", message = "Đăng nhập Google chưa được cấu hình. Hãy khai báo GOOGLE_CLIENT_ID trong .env." }, statusCode: StatusCodes.Status503ServiceUnavailable);

    var identity = await verifier.VerifyAsync(req.Credential, ct);
    if (identity is null)
        return Results.Json(new { code = "InvalidGoogleToken", message = "Không thể xác minh tài khoản Google." }, statusCode: StatusCodes.Status401Unauthorized);

    var user = await db.Users.SingleOrDefaultAsync(x => x.GoogleSubject == identity.Subject, ct)
        ?? await db.Users.SingleOrDefaultAsync(x => x.Email == identity.Email, ct);
    var created = false;

    if (user is null)
    {
        user = new AppUser
        {
            FullName = identity.FullName,
            Email = identity.Email,
            GoogleSubject = identity.Subject,
            Role = "Bidder",
            CreatedMethod = "Google",
            EmailVerified = true,
            LastLoginAt = DateTimeOffset.UtcNow
        };
        db.Users.Add(user);
        created = true;
    }
    else
    {
        if (!user.IsActive) return Results.Json(new { code = "AccountDisabled", message = "Tài khoản đã bị khóa." }, statusCode: StatusCodes.Status403Forbidden);
        user.GoogleSubject ??= identity.Subject;
        user.Email ??= identity.Email;
        user.EmailVerified = true;
        user.LastLoginAt = DateTimeOffset.UtcNow;
    }

    if (created) AddUserRegisteredOutbox(db, user, "Google", GetCorrelationId(http));
    await db.SaveChangesAsync(ct);
    return Results.Ok(ToAuthResponse(user, jwt, "Google"));
});

app.MapPost("/auth/phone/request-otp", async (RequestPhoneOtpRequest req, AuthDbContext db, IOptions<PhoneOtpOptions> optionAccessor, TwilioVerifyClient twilio, JwtOptions jwt, IHostEnvironment env, CancellationToken ct) =>
{
    var options = optionAccessor.Value;
    if (!options.Enabled) return Results.Json(new { code = "PhoneOtpDisabled", message = "Đăng nhập OTP đang tắt." }, statusCode: StatusCodes.Status503ServiceUnavailable);

    var phone = NormalizeVietnamPhone(req.PhoneNumber);
    if (phone is null) return Results.BadRequest(new { code = "InvalidPhone", message = "Số điện thoại không hợp lệ. Ví dụ: 0901234567 hoặc +84901234567." });

    if (string.Equals(options.Mode, "Twilio", StringComparison.OrdinalIgnoreCase))
    {
        if (!twilio.Enabled) return Results.Json(new { code = "TwilioNotConfigured", message = "Twilio Verify chưa được cấu hình đầy đủ." }, statusCode: StatusCodes.Status503ServiceUnavailable);
        var sent = await twilio.SendAsync(phone, ct);
        return sent ? Results.Ok(new { sent = true, mode = "Twilio", expiresInSeconds = 600 }) : Results.Json(new { code = "OtpSendFailed", message = "Không gửi được OTP. Hãy kiểm tra cấu hình Twilio." }, statusCode: StatusCodes.Status502BadGateway);
    }

    var recent = await db.PhoneOtpChallenges.Where(x => x.PhoneNumber == phone).OrderByDescending(x => x.CreatedAt).FirstOrDefaultAsync(ct);
    if (recent is not null && recent.CreatedAt > DateTimeOffset.UtcNow.AddSeconds(-45))
        return Results.Json(new { code = "OtpTooFrequent", message = "Vui lòng chờ 45 giây trước khi gửi lại OTP." }, statusCode: StatusCodes.Status429TooManyRequests);

    var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
    db.PhoneOtpChallenges.Add(new PhoneOtpChallenge
    {
        PhoneNumber = phone,
        CodeHash = HashOtp(phone, code, jwt.Secret),
        ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(Math.Clamp(options.ExpirationMinutes, 1, 15))
    });
    await db.SaveChangesAsync(ct);
    return Results.Ok(new
    {
        sent = true,
        mode = "Mock",
        expiresInSeconds = Math.Clamp(options.ExpirationMinutes, 1, 15) * 60,
        demoCode = CanExposeDemoCodes(env) && options.ExposeDemoCode ? code : null
    });
});

app.MapPost("/auth/phone/verify-otp", async (VerifyPhoneOtpRequest req, AuthDbContext db, IOptions<PhoneOtpOptions> optionAccessor, TwilioVerifyClient twilio, JwtOptions jwt, HttpContext http, CancellationToken ct) =>
{
    var options = optionAccessor.Value;
    if (!options.Enabled) return Results.Json(new { code = "PhoneOtpDisabled", message = "Đăng nhập OTP đang tắt." }, statusCode: StatusCodes.Status503ServiceUnavailable);

    var phone = NormalizeVietnamPhone(req.PhoneNumber);
    if (phone is null || string.IsNullOrWhiteSpace(req.Code)) return Results.BadRequest(new { code = "InvalidOtp", message = "Số điện thoại hoặc OTP không hợp lệ." });

    var verified = false;
    if (string.Equals(options.Mode, "Twilio", StringComparison.OrdinalIgnoreCase))
    {
        verified = await twilio.VerifyAsync(phone, req.Code.Trim(), ct);
    }
    else
    {
        var challenge = await db.PhoneOtpChallenges.Where(x => x.PhoneNumber == phone && !x.IsUsed).OrderByDescending(x => x.CreatedAt).FirstOrDefaultAsync(ct);
        if (challenge is not null && challenge.ExpiresAt > DateTimeOffset.UtcNow && challenge.Attempts < 5)
        {
            challenge.Attempts++;
            verified = CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(challenge.CodeHash),
                Encoding.UTF8.GetBytes(HashOtp(phone, req.Code.Trim(), jwt.Secret)));
            if (verified) challenge.IsUsed = true;
        }
    }

    if (!verified)
    {
        await db.SaveChangesAsync(ct);
        return Results.Json(new { code = "InvalidOtp", message = "Mã OTP sai hoặc đã hết hạn." }, statusCode: StatusCodes.Status401Unauthorized);
    }

    var email = string.IsNullOrWhiteSpace(req.Email) ? null : NormalizeEmail(req.Email);
    if (email is not null && !IsValidEmail(email)) return Results.BadRequest(new { code = "InvalidEmail", message = "Email không hợp lệ." });

    var user = await db.Users.SingleOrDefaultAsync(x => x.PhoneNumber == phone, ct);
    var created = false;
    if (user is null)
    {
        if (email is not null && await db.Users.AnyAsync(x => x.Email == email, ct))
            return Results.Conflict(new { code = "EmailExists", message = "Email đã thuộc một tài khoản khác." });

        var fullName = string.IsNullOrWhiteSpace(req.FullName) ? $"Người dùng {phone[^4..]}" : req.FullName.Trim();
        user = new AppUser
        {
            FullName = fullName,
            Email = email,
            PhoneNumber = phone,
            Role = "Bidder",
            CreatedMethod = "PhoneOtp",
            PhoneVerified = true,
            EmailVerified = false,
            LastLoginAt = DateTimeOffset.UtcNow
        };
        db.Users.Add(user);
        created = true;
    }
    else
    {
        if (!user.IsActive) return Results.Json(new { code = "AccountDisabled", message = "Tài khoản đã bị khóa." }, statusCode: StatusCodes.Status403Forbidden);
        user.PhoneVerified = true;
        user.LastLoginAt = DateTimeOffset.UtcNow;
        if (user.Email is null && email is not null) user.Email = email;
        if (!string.IsNullOrWhiteSpace(req.FullName) && user.FullName.StartsWith("Người dùng ", StringComparison.Ordinal)) user.FullName = req.FullName.Trim();
    }

    if (created) AddUserRegisteredOutbox(db, user, "PhoneOtp", GetCorrelationId(http));
    await db.SaveChangesAsync(ct);
    return Results.Ok(ToAuthResponse(user, jwt, "PhoneOtp"));
});

app.MapGet("/auth/me", async (ClaimsPrincipal principal, AuthDbContext db) =>
{
    if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Results.Unauthorized();
    var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == userId && x.IsActive);
    return user is null ? Results.Unauthorized() : Results.Ok(new
    {
        user.UserId,
        user.FullName,
        user.Email,
        user.PhoneNumber,
        user.Role,
        user.EmailVerified,
        user.PhoneVerified,
        authMethod = user.CreatedMethod
    });
}).RequireAuthorization();

app.MapGet("/auth/admin/users", async (string? search, string? role, string? status, AuthDbContext db) =>
{
    var query = db.Users.AsNoTracking().AsQueryable();
    if (!string.IsNullOrWhiteSpace(search))
    {
        var text = search.Trim().ToLowerInvariant();
        query = query.Where(x =>
            x.FullName.ToLower().Contains(text) ||
            (x.Email != null && x.Email.ToLower().Contains(text)) ||
            (x.PhoneNumber != null && x.PhoneNumber.Contains(text)));
    }
    if (!string.IsNullOrWhiteSpace(role) && !string.Equals(role, "All", StringComparison.OrdinalIgnoreCase))
        query = query.Where(x => x.Role == role);
    if (!string.IsNullOrWhiteSpace(status) && !string.Equals(status, "All", StringComparison.OrdinalIgnoreCase))
    {
        var active = string.Equals(status, "Active", StringComparison.OrdinalIgnoreCase);
        query = query.Where(x => x.IsActive == active);
    }

    var users = await query.OrderByDescending(x => x.CreatedAt).Take(200).ToListAsync();
    return Results.Ok(users.Select(x => new
    {
        x.UserId,
        x.FullName,
        x.Email,
        x.PhoneNumber,
        x.Role,
        x.CreatedMethod,
        x.EmailVerified,
        x.PhoneVerified,
        x.IsActive,
        x.CreatedAt,
        x.LastLoginAt,
        x.LockedUntil,
        x.FailedLoginCount,
        x.PasswordChangedAt
    }));
}).RequireAuthorization("AdminOnly");

app.MapPatch("/auth/admin/users/{userId:guid}", async (Guid userId, UpdateUserAdminRequest req, ClaimsPrincipal principal, HttpContext http, AuthDbContext db) =>
{
    if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var currentUserId)) return Results.Unauthorized();
    var user = await db.Users.SingleOrDefaultAsync(x => x.UserId == userId);
    if (user is null) return Results.NotFound();

    var requestedRole = string.IsNullOrWhiteSpace(req.Role) ? null : req.Role.Trim();
    if (requestedRole is not null && requestedRole is not ("Admin" or "Bidder"))
        return Results.BadRequest(new { code = "InvalidRole", message = "Vai trò chỉ có thể là Admin hoặc Bidder." });

    if (user.UserId == currentUserId && ((requestedRole is not null && requestedRole != "Admin") || req.IsActive == false))
        return Results.Conflict(new { code = "CannotLockSelf", message = "Không thể tự hạ quyền hoặc khóa tài khoản đang đăng nhập." });

    var before = new { user.Role, user.IsActive };
    if (requestedRole is not null) user.Role = requestedRole;
    if (req.IsActive.HasValue)
    {
        user.IsActive = req.IsActive.Value;
        if (!user.IsActive) user.TokenVersion++;
    }
    AddAudit(db, principal, http, "UserUpdated", "User", user.UserId.ToString(), user.FullName, req.Reason, new { before, after = new { user.Role, user.IsActive } });
    await db.SaveChangesAsync();

    return Results.Ok(ToAdminUser(user));
}).RequireAuthorization("AdminOnly");

app.MapGet("/auth/admin/users/{userId:guid}", async (Guid userId, AuthDbContext db) =>
{
    var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == userId);
    if (user is null) return Results.NotFound();
    var audits = await db.AdminAuditLogs.AsNoTracking().Where(x => x.TargetId == userId.ToString()).OrderByDescending(x => x.CreatedAt).Take(30).ToListAsync();
    return Results.Ok(new { user = ToAdminUser(user), auditLogs = audits });
}).RequireAuthorization("AdminOnly");

app.MapPost("/auth/admin/users/{userId:guid}/revoke-sessions", async (Guid userId, AdminUserCommandRequest req, ClaimsPrincipal principal, HttpContext http, AuthDbContext db) =>
{
    var user = await db.Users.SingleOrDefaultAsync(x => x.UserId == userId);
    if (user is null) return Results.NotFound();
    user.TokenVersion++;
    AddAudit(db, principal, http, "SessionsRevoked", "User", user.UserId.ToString(), user.FullName, req.Reason, new { user.TokenVersion });
    await db.SaveChangesAsync();
    return Results.Ok(new { revoked = true, userId, user.TokenVersion });
}).RequireAuthorization("AdminOnly");

app.MapPost("/auth/admin/users/{userId:guid}/unlock-login", async (Guid userId, AdminUserCommandRequest req, ClaimsPrincipal principal, HttpContext http, AuthDbContext db) =>
{
    var user = await db.Users.SingleOrDefaultAsync(x => x.UserId == userId);
    if (user is null) return Results.NotFound();
    user.FailedLoginCount = 0;
    user.LockedUntil = null;
    AddAudit(db, principal, http, "LoginUnlocked", "User", user.UserId.ToString(), user.FullName, req.Reason, null);
    await db.SaveChangesAsync();
    return Results.Ok(ToAdminUser(user));
}).RequireAuthorization("AdminOnly");

app.MapGet("/auth/admin/audit-logs", async (int? page, int? pageSize, string? search, string? action, AuthDbContext db) =>
{
    var currentPage = Math.Max(1, page ?? 1);
    var size = Math.Clamp(pageSize ?? 25, 10, 100);
    var query = db.AdminAuditLogs.AsNoTracking().AsQueryable();
    if (!string.IsNullOrWhiteSpace(search))
    {
        var text = search.Trim().ToLowerInvariant();
        query = query.Where(x => x.ActorName.ToLower().Contains(text) || (x.TargetName != null && x.TargetName.ToLower().Contains(text)) || (x.Reason != null && x.Reason.ToLower().Contains(text)));
    }
    if (!string.IsNullOrWhiteSpace(action) && !string.Equals(action, "All", StringComparison.OrdinalIgnoreCase)) query = query.Where(x => x.Action == action);
    var total = await query.CountAsync();
    var items = await query.OrderByDescending(x => x.CreatedAt).Skip((currentPage - 1) * size).Take(size).ToListAsync();
    return Results.Ok(new { items, total, page = currentPage, pageSize = size, totalPages = (int)Math.Ceiling(total / (double)size) });
}).RequireAuthorization("AdminOnly");

app.MapGet("/internal/users/{userId:guid}", async (Guid userId, HttpRequest request, AuthDbContext db, IOptions<InternalApiOptions> options) =>
{
    if (!request.Headers.TryGetValue("X-Internal-Key", out var key) || !SecureEquals(key.ToString(), options.Value.Key))
        return Results.Unauthorized();

    var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == userId && x.IsActive);
    return user is null ? Results.NotFound() : Results.Ok(new { user.UserId, user.FullName, user.Email, user.PhoneNumber });
});

app.MapHealthChecks("/health");
app.Run();

static string GetCorrelationId(HttpContext http)
{
    if (http.Request.Headers.TryGetValue(CorrelationId.HeaderName, out var value))
    {
        var text = value.ToString();
        if (!string.IsNullOrWhiteSpace(text)) return text;
    }
    return CorrelationId.New();
}

static bool CanExposeDemoCodes(IHostEnvironment env) => env.IsDevelopment();

static bool SecureEquals(string left, string right)
{
    var leftBytes = Encoding.UTF8.GetBytes(left ?? string.Empty);
    var rightBytes = Encoding.UTF8.GetBytes(right ?? string.Empty);
    return leftBytes.Length == rightBytes.Length && CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
}

static bool IsStrongEnough(string? password) => !string.IsNullOrWhiteSpace(password) && password.Length >= 8 && password.Any(char.IsLetter) && password.Any(char.IsDigit);
static bool IsStrongPassword(string? password) => !string.IsNullOrWhiteSpace(password) && password.Length >= 8 && password.Any(char.IsUpper) && password.Any(char.IsLower) && password.Any(char.IsDigit) && password.Any(ch => !char.IsLetterOrDigit(ch));
static string GenerateOtp() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
static bool SecureHashEquals(string left, string right) => SecureEquals(left, right);
static string MaskEmail(string email)
{
    var parts = email.Split('@', 2);
    if (parts.Length != 2) return email;
    var local = parts[0];
    var visible = local.Length <= 2 ? local[..1] : local[..2];
    return $"{visible}{new string('*', Math.Max(2, local.Length - visible.Length))}@{parts[1]}";
}
static string MaskPhone(string phone) => phone.Length <= 6 ? phone : $"{phone[..3]}***{phone[^3..]}";
static bool IsValidEmail(string? email) => !string.IsNullOrWhiteSpace(email) && email.Length <= 256 && email.Contains('@') && email.IndexOf('@') > 0 && email.LastIndexOf('.') > email.IndexOf('@');
static string NormalizeEmail(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

static string? NormalizeVietnamPhone(string? input)
{
    if (string.IsNullOrWhiteSpace(input)) return null;
    var raw = new string(input.Where(c => char.IsDigit(c) || c == '+').ToArray());
    if (raw.StartsWith("+84") && raw.Length is >= 11 and <= 13) return raw;
    if (raw.StartsWith("84") && raw.Length is >= 10 and <= 12) return "+" + raw;
    if (raw.StartsWith('0') && raw.Length is >= 9 and <= 11) return "+84" + raw[1..];
    return null;
}

static string HashPassword(string password)
{
    const int iterations = 120_000;
    var salt = RandomNumberGenerator.GetBytes(16);
    var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, 32);
    return $"pbkdf2-sha256${iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
}

static bool VerifyPassword(string password, string stored)
{
    var parts = stored.Split('$');
    if (parts.Length != 4 || parts[0] != "pbkdf2-sha256" || !int.TryParse(parts[1], out var iterations)) return false;
    try
    {
        var salt = Convert.FromBase64String(parts[2]);
        var expected = Convert.FromBase64String(parts[3]);
        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
    catch { return false; }
}

static string HashOtp(string phone, string code, string pepper) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{phone}:{code}:{pepper}")));

static AuthResponse ToAuthResponse(AppUser user, JwtOptions jwt, string authMethod) => new(
    user.UserId, user.FullName, user.Email, user.PhoneNumber, user.Role, user.EmailVerified, user.PhoneVerified, authMethod, CreateToken(user, jwt, authMethod));

static string CreateToken(AppUser user, JwtOptions jwt, string authMethod)
{
    var claims = new List<Claim>
    {
        new(ClaimTypes.NameIdentifier, user.UserId.ToString()),
        new(ClaimTypes.Name, user.FullName),
        new(ClaimTypes.Role, user.Role),
        new("auth_method", authMethod),
        new("token_version", user.TokenVersion.ToString())
    };
    if (!string.IsNullOrWhiteSpace(user.Email)) claims.Add(new Claim(ClaimTypes.Email, user.Email));
    if (!string.IsNullOrWhiteSpace(user.PhoneNumber)) claims.Add(new Claim(ClaimTypes.MobilePhone, user.PhoneNumber));

    var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Secret));
    var token = new JwtSecurityToken(jwt.Issuer, jwt.Audience, claims, expires: DateTime.UtcNow.AddHours(8), signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
    return new JwtSecurityTokenHandler().WriteToken(token);
}

static void AddUserRegisteredOutbox(AuthDbContext db, AppUser user, string method, string correlationId)
{
    var evt = new UserRegisteredEvent(Guid.NewGuid(), "UserRegistered", DateTimeOffset.UtcNow, correlationId, user.UserId, user.FullName, user.Email, user.PhoneNumber, method);
    db.OutboxMessages.Add(new OutboxMessage { EventType = evt.EventType, AggregateId = user.UserId, PayloadJson = JsonSerializer.Serialize(evt) });
}

static object ToAdminUser(AppUser user) => new
{
    user.UserId,
    user.FullName,
    user.Email,
    user.PhoneNumber,
    user.Role,
    user.CreatedMethod,
    user.EmailVerified,
    user.PhoneVerified,
    user.IsActive,
    user.CreatedAt,
    user.LastLoginAt,
    user.LockedUntil,
    user.FailedLoginCount,
    user.PasswordChangedAt
};

static void AddAudit(AuthDbContext db, ClaimsPrincipal principal, HttpContext http, string action, string targetType, string? targetId, string? targetName, string? reason, object? details)
{
    Guid? actorId = Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var parsed) ? parsed : null;
    db.AdminAuditLogs.Add(new AdminAuditLog
    {
        ActorUserId = actorId,
        ActorName = principal.FindFirstValue(ClaimTypes.Name) ?? "System",
        Action = action,
        TargetType = targetType,
        TargetId = targetId,
        TargetName = targetName,
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
        DetailsJson = details is null ? null : JsonSerializer.Serialize(details),
        IpAddress = http.Connection.RemoteIpAddress?.ToString(),
        CorrelationId = GetCorrelationId(http)
    });
}

static void AddRegistrationEmailOtpOutbox(AuthDbContext db, PendingRegistration pending, string code, string correlationId)
{
    var evt = new RegistrationEmailOtpRequestedEvent(Guid.NewGuid(), "RegistrationEmailOtpRequested", DateTimeOffset.UtcNow, correlationId, pending.PendingRegistrationId, pending.FullName, pending.Email, code, pending.ExpiresAt);
    db.OutboxMessages.Add(new OutboxMessage { EventType = evt.EventType, AggregateId = pending.PendingRegistrationId, PayloadJson = JsonSerializer.Serialize(evt) });
}

static void AddPasswordResetOtpOutbox(AuthDbContext db, PasswordResetChallenge challenge, AppUser user, string code, string correlationId)
{
    var evt = new PasswordResetOtpRequestedEvent(Guid.NewGuid(), "PasswordResetOtpRequested", DateTimeOffset.UtcNow, correlationId, challenge.PasswordResetChallengeId, user.UserId, user.FullName, challenge.Email, code, challenge.ExpiresAt);
    db.OutboxMessages.Add(new OutboxMessage { EventType = evt.EventType, AggregateId = user.UserId, PayloadJson = JsonSerializer.Serialize(evt) });
}

static async Task SeedUser(
    AuthDbContext db,
    Guid userId,
    string fullName,
    string email,
    string password,
    string role,
    string? phoneNumber = null,
    bool phoneVerified = false)
{
    email = NormalizeEmail(email);
    var normalizedPhone = string.IsNullOrWhiteSpace(phoneNumber)
        ? null
        : NormalizeVietnamPhone(phoneNumber);

    var existing = await db.Users.SingleOrDefaultAsync(x => x.Email == email);
    if (existing is not null)
    {
        // Keep stable demo identities compatible with upgraded databases.
        if (string.IsNullOrWhiteSpace(existing.PhoneNumber) && normalizedPhone is not null)
            existing.PhoneNumber = normalizedPhone;
        existing.EmailVerified = true;
        existing.PhoneVerified = existing.PhoneVerified || phoneVerified;
        existing.IsActive = true;
        await db.SaveChangesAsync();
        return;
    }

    db.Users.Add(new AppUser
    {
        UserId = userId,
        FullName = fullName,
        Email = email,
        PhoneNumber = normalizedPhone,
        PasswordHash = HashPassword(password),
        Role = role,
        CreatedMethod = "Local",
        EmailVerified = true,
        PhoneVerified = phoneVerified
    });
    await db.SaveChangesAsync();
}
