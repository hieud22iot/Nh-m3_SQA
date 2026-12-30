using System.Security.Claims;
using System.Text;
using System.Text.Json;
using AuctionService;
using AuctionService.Data;
using AuctionService.Domain;
using AuctionService.Workers;
using BuildingBlocks.Correlation;
using BuildingBlocks.Events;
using BuildingBlocks.Messaging;
using BuildingBlocks.Outbox;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AuctionDbContext>(opt => opt.UseSqlServer(builder.Configuration.GetConnectionString("Default")));
builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection("RabbitMq"));
builder.Services.AddSingleton<IEventBus, RabbitMqEventBus>();
builder.Services.AddHostedService<AuctionOutboxPublisher>();
builder.Services.AddHostedService<WinningBidCalculatedConsumer>();
builder.Services.AddHostedService<AuctionProjectionConsumer>();
builder.Services.AddHostedService<AuctionLifecycleWorker>();
builder.Services.AddHealthChecks().AddDbContextCheck<AuctionDbContext>();

var jwt = builder.Configuration.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(opt =>
{
    opt.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ClockSkew = TimeSpan.FromSeconds(15),
        ValidIssuer = jwt.Issuer,
        ValidAudience = jwt.Audience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Secret))
    };
});
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdminOnly", policy => policy.RequireRole("Admin"));
    options.AddPolicy("BidderOnly", policy => policy.RequireRole("Bidder", "Admin"));
});

var app = builder.Build();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AuctionDbContext>();
    await db.Database.EnsureCreatedAsync();
    await SeedAuctions(db);
}

app.MapGet("/auctions", async (string? status, string? search, AuctionDbContext db) =>
{
    var query = db.Auctions.AsNoTracking().Include(x => x.Participants).AsQueryable();
    if (!string.IsNullOrWhiteSpace(status)) query = query.Where(x => x.Status == status);
    if (!string.IsNullOrWhiteSpace(search))
    {
        var text = search.Trim();
        query = query.Where(x => x.PlateNumber.Contains(text) || x.ProvinceCode.Contains(text));
    }
    var items = await query.OrderBy(x => x.StartTime).ToListAsync();
    return Results.Ok(items.Select(ToPublicDto));
});

app.MapGet("/auctions/{auctionId:guid}", async (Guid auctionId, AuctionDbContext db) =>
{
    var auction = await db.Auctions.AsNoTracking().Include(x => x.Participants).SingleOrDefaultAsync(x => x.AuctionId == auctionId);
    return auction is null ? Results.NotFound() : Results.Ok(ToPublicDto(auction));
});

app.MapGet("/auctions/{auctionId:guid}/result", async (Guid auctionId, AuctionDbContext db) =>
{
    var auction = await db.Auctions.AsNoTracking().SingleOrDefaultAsync(x => x.AuctionId == auctionId);
    if (auction is null) return Results.NotFound();
    if (auction.Status is not (AuctionStatus.Closed or AuctionStatus.Completed)) return Results.Conflict(new { code = "ResultNotReady", message = "Phiên đấu giá chưa kết thúc." });
    return Results.Ok(new { auction.AuctionId, auction.PlateNumber, auction.Status, auction.WinningAmount, winnerCode = MaskUser(auction.WinnerUserId), auction.ClosedAt, auction.ExtensionCount });
});

app.MapPost("/auctions", async (CreateAuctionRequest req, HttpContext http, AuctionDbContext db) =>
{
    var error = Validate(req.RegistrationStartTime, req.RegistrationEndTime, req.StartTime, req.EndTime, req.StartingPrice, req.StepPrice, req.DepositAmount);
    if (error is not null) return Results.BadRequest(new { code = "InvalidAuction", message = error });

    var auction = new Auction
    {
        PlateNumber = NormalizePlate(req.PlateNumber),
        ProvinceCode = req.ProvinceCode.Trim(),
        VehicleType = req.VehicleType.Trim(),
        Description = req.Description?.Trim() ?? string.Empty,
        RegistrationStartTime = req.RegistrationStartTime,
        RegistrationEndTime = req.RegistrationEndTime,
        StartTime = req.StartTime,
        OriginalEndTime = req.EndTime,
        CurrentEndTime = req.EndTime,
        StartingPrice = req.StartingPrice,
        StepPrice = req.StepPrice,
        DepositAmount = req.DepositAmount,
        Status = req.Publish ? AuctionStatus.RegistrationOpen : AuctionStatus.Draft
    };
    db.Auctions.Add(auction);
    QueueCreated(db, auction, Correlation(http));
    await db.SaveChangesAsync();
    return Results.Created($"/auctions/{auction.AuctionId}", ToPublicDto(auction));
}).RequireAuthorization("AdminOnly");

app.MapPut("/auctions/{auctionId:guid}", async (Guid auctionId, UpdateAuctionRequest req, AuctionDbContext db) =>
{
    var auction = await db.Auctions.SingleOrDefaultAsync(x => x.AuctionId == auctionId);
    if (auction is null) return Results.NotFound();
    if (auction.Status is not (AuctionStatus.Draft or AuctionStatus.RegistrationOpen)) return Results.Conflict(new { code = "AuctionLocked", message = "Chỉ được sửa phiên chưa bắt đầu." });
    var error = Validate(req.RegistrationStartTime, req.RegistrationEndTime, req.StartTime, req.EndTime, req.StartingPrice, req.StepPrice, req.DepositAmount);
    if (error is not null) return Results.BadRequest(new { code = "InvalidAuction", message = error });

    auction.PlateNumber = NormalizePlate(req.PlateNumber);
    auction.ProvinceCode = req.ProvinceCode.Trim();
    auction.VehicleType = req.VehicleType.Trim();
    auction.Description = req.Description?.Trim() ?? string.Empty;
    auction.RegistrationStartTime = req.RegistrationStartTime;
    auction.RegistrationEndTime = req.RegistrationEndTime;
    auction.StartTime = req.StartTime;
    auction.OriginalEndTime = req.EndTime;
    auction.CurrentEndTime = req.EndTime;
    auction.StartingPrice = req.StartingPrice;
    auction.StepPrice = req.StepPrice;
    auction.DepositAmount = req.DepositAmount;
    auction.UpdatedAt = DateTimeOffset.UtcNow;
    await db.SaveChangesAsync();
    return Results.Ok(ToPublicDto(auction));
}).RequireAuthorization("AdminOnly");

app.MapPost("/auctions/{auctionId:guid}/publish", async (Guid auctionId, AuctionDbContext db) =>
{
    var auction = await db.Auctions.SingleOrDefaultAsync(x => x.AuctionId == auctionId);
    if (auction is null) return Results.NotFound();
    if (auction.Status != AuctionStatus.Draft) return Results.Conflict(new { message = "Phiên không ở trạng thái bản nháp." });
    auction.Status = AuctionStatus.RegistrationOpen;
    auction.UpdatedAt = DateTimeOffset.UtcNow;
    await db.SaveChangesAsync();
    return Results.Ok(ToPublicDto(auction));
}).RequireAuthorization("AdminOnly");

app.MapPost("/auctions/{auctionId:guid}/open", async (Guid auctionId, HttpContext http, AuctionDbContext db) =>
{
    var auction = await db.Auctions.SingleOrDefaultAsync(x => x.AuctionId == auctionId);
    if (auction is null) return Results.NotFound();
    if (auction.Status is not (AuctionStatus.RegistrationOpen or AuctionStatus.Ready)) return Results.Conflict(new { message = "Phiên không thể mở ở trạng thái hiện tại." });
    if (auction.CurrentEndTime <= DateTimeOffset.UtcNow) return Results.Conflict(new { message = "Thời gian kết thúc đã qua." });
    await OpenAuction(db, auction, Correlation(http));
    return Results.Ok(ToPublicDto(auction));
}).RequireAuthorization("AdminOnly");

app.MapPost("/auctions/{auctionId:guid}/close", async (Guid auctionId, HttpContext http, AuctionDbContext db) =>
{
    var auction = await db.Auctions.SingleOrDefaultAsync(x => x.AuctionId == auctionId);
    if (auction is null) return Results.NotFound();
    if (auction.Status != AuctionStatus.Open) return Results.Conflict(new { message = "Chỉ phiên đang mở mới có thể đóng." });
    auction.Status = AuctionStatus.Closing;
    auction.UpdatedAt = DateTimeOffset.UtcNow;
    var now = DateTimeOffset.UtcNow;
    var evt = new AuctionClosedEvent(Guid.NewGuid(), "AuctionClosed", now, Correlation(http), auctionId, "AdminClosed", now);
    db.OutboxMessages.Add(new OutboxMessage { EventType = evt.EventType, AggregateId = auctionId, PayloadJson = JsonSerializer.Serialize(evt) });
    await db.SaveChangesAsync();
    return Results.Accepted($"/auctions/{auctionId}", new { auctionId, status = AuctionStatus.Closing });
}).RequireAuthorization("AdminOnly");

app.MapPost("/auctions/{auctionId:guid}/cancel", async (Guid auctionId, AuctionDbContext db) =>
{
    var auction = await db.Auctions.SingleOrDefaultAsync(x => x.AuctionId == auctionId);
    if (auction is null) return Results.NotFound();
    if (auction.Status is AuctionStatus.Closed or AuctionStatus.Completed) return Results.Conflict(new { message = "Không thể hủy phiên đã kết thúc." });
    auction.Status = AuctionStatus.Cancelled;
    auction.UpdatedAt = DateTimeOffset.UtcNow;
    await db.SaveChangesAsync();
    return Results.Ok(ToPublicDto(auction));
}).RequireAuthorization("AdminOnly");

app.MapPost("/auctions/{auctionId:guid}/registrations", async (Guid auctionId, ClaimsPrincipal principal, HttpContext http, AuctionDbContext db) =>
{
    if (!TryUserId(principal, out var userId)) return Results.Unauthorized();
    var auction = await db.Auctions.SingleOrDefaultAsync(x => x.AuctionId == auctionId);
    if (auction is null) return Results.NotFound();
    var now = DateTimeOffset.UtcNow;
    if (auction.Status is not (AuctionStatus.RegistrationOpen or AuctionStatus.Ready) || now < auction.RegistrationStartTime || now > auction.RegistrationEndTime)
        return Results.Conflict(new { code = "RegistrationClosed", message = "Phiên hiện không nhận đăng ký." });

    var existing = await db.Participants.SingleOrDefaultAsync(x => x.AuctionId == auctionId && x.UserId == userId);
    if (existing is not null) return Results.Ok(ToRegistrationDto(existing));

    var participant = new AuctionParticipant { AuctionId = auctionId, UserId = userId, DepositAmount = auction.DepositAmount };
    db.Participants.Add(participant);
    var evt = new AuctionRegistrationCreatedEvent(Guid.NewGuid(), "AuctionRegistrationCreated", now, Correlation(http), auctionId, userId, auction.DepositAmount);
    db.OutboxMessages.Add(new OutboxMessage { EventType = evt.EventType, AggregateId = auctionId, PayloadJson = JsonSerializer.Serialize(evt) });
    await db.SaveChangesAsync();
    return Results.Accepted($"/auctions/{auctionId}/registrations/me", ToRegistrationDto(participant));
}).RequireAuthorization("BidderOnly");

app.MapGet("/auctions/{auctionId:guid}/registrations/me", async (Guid auctionId, ClaimsPrincipal principal, AuctionDbContext db) =>
{
    if (!TryUserId(principal, out var userId)) return Results.Unauthorized();
    var registration = await db.Participants.AsNoTracking().SingleOrDefaultAsync(x => x.AuctionId == auctionId && x.UserId == userId);
    return registration is null ? Results.NotFound() : Results.Ok(ToRegistrationDto(registration));
}).RequireAuthorization("BidderOnly");

app.MapGet("/auctions/{auctionId:guid}/registrations", async (Guid auctionId, AuctionDbContext db) =>
{
    var items = await db.Participants.AsNoTracking().Where(x => x.AuctionId == auctionId).OrderByDescending(x => x.RegisteredAt).ToListAsync();
    return Results.Ok(items.Select(ToRegistrationDto));
}).RequireAuthorization("AdminOnly");

app.MapHealthChecks("/health");
app.Run();

static async Task OpenAuction(AuctionDbContext db, Auction auction, string correlationId)
{
    auction.Status = AuctionStatus.Open;
    auction.UpdatedAt = DateTimeOffset.UtcNow;
    var evt = new AuctionOpenedEvent(Guid.NewGuid(), "AuctionOpened", DateTimeOffset.UtcNow, correlationId, auction.AuctionId, auction.StartTime, auction.OriginalEndTime, auction.CurrentEndTime, auction.StartingPrice, auction.StepPrice, auction.ExtensionThresholdSeconds, auction.ExtensionDurationSeconds);
    db.OutboxMessages.Add(new OutboxMessage { EventType = evt.EventType, AggregateId = auction.AuctionId, PayloadJson = JsonSerializer.Serialize(evt) });
    await db.SaveChangesAsync();
}

static object ToPublicDto(Auction x) => new
{
    x.AuctionId, x.PlateNumber, x.ProvinceCode, x.VehicleType, x.Description,
    x.RegistrationStartTime, x.RegistrationEndTime, x.StartTime,
    x.OriginalEndTime, x.CurrentEndTime, endTime = x.CurrentEndTime,
    x.StartingPrice, x.StepPrice, x.DepositAmount,
    x.ExtensionThresholdSeconds, x.ExtensionDurationSeconds, x.ExtensionCount,
    x.Status, participantCount = x.Participants.Count, x.WinningAmount, x.ClosedAt, x.CreatedAt, x.UpdatedAt
};

static object ToRegistrationDto(AuctionParticipant x) => new { x.AuctionParticipantId, x.AuctionId, x.UserId, x.Status, x.DepositAmount, x.RegisteredAt, x.EligibleAt };
static string MaskUser(Guid? id) => id.HasValue ? $"NĐG-{id.Value.ToString("N")[..6].ToUpperInvariant()}" : string.Empty;
static string NormalizePlate(string value) => value.Trim().ToUpperInvariant().Replace(" ", string.Empty);
static string Correlation(HttpContext http) => http.Items[CorrelationId.HeaderName]?.ToString() ?? CorrelationId.New();
static bool TryUserId(ClaimsPrincipal user, out Guid id) => Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out id);

static string? Validate(DateTimeOffset registrationStart, DateTimeOffset registrationEnd, DateTimeOffset start, DateTimeOffset end, decimal startingPrice, decimal stepPrice, decimal deposit)
{
    if (registrationEnd <= registrationStart) return "Thời gian đóng đăng ký phải sau thời gian mở đăng ký.";
    if (start < registrationEnd) return "Thời gian bắt đầu phải sau hoặc bằng thời gian đóng đăng ký.";
    if (end <= start) return "Thời gian kết thúc phải sau thời gian bắt đầu.";
    if (startingPrice <= 0 || stepPrice <= 0 || deposit <= 0) return "Các mức tiền phải lớn hơn 0.";
    if (deposit > startingPrice) return "Tiền đặt trước không được lớn hơn giá khởi điểm.";
    return null;
}

static void QueueCreated(AuctionDbContext db, Auction auction, string correlationId)
{
    var evt = new AuctionCreatedEvent(Guid.NewGuid(), "AuctionCreated", DateTimeOffset.UtcNow, correlationId, auction.AuctionId, auction.PlateNumber, auction.ProvinceCode, auction.VehicleType, auction.RegistrationEndTime, auction.StartTime, auction.OriginalEndTime, auction.StartingPrice, auction.StepPrice, auction.DepositAmount);
    db.OutboxMessages.Add(new OutboxMessage { EventType = evt.EventType, AggregateId = auction.AuctionId, PayloadJson = JsonSerializer.Serialize(evt) });
}

static async Task SeedAuctions(AuctionDbContext db)
{
    if (await db.Auctions.AnyAsync()) return;
    var now = DateTimeOffset.UtcNow;
    var samples = new[]
    {
        new Auction
        {
            PlateNumber = "30K-888.88", ProvinceCode = "30", VehicleType = "Ô tô", Description = "Biển số ngũ quý 8, phiên demo đang diễn ra.",
            RegistrationStartTime = now.AddDays(-1), RegistrationEndTime = now.AddMinutes(-5), StartTime = now.AddMinutes(-2), OriginalEndTime = now.AddMinutes(12), CurrentEndTime = now.AddMinutes(12),
            StartingPrice = 100_000_000, StepPrice = 5_000_000, DepositAmount = 20_000_000, Status = AuctionStatus.Open
        },
        new Auction
        {
            PlateNumber = "51L-686.86", ProvinceCode = "51", VehicleType = "Ô tô", Description = "Biển số dễ nhớ, đăng ký đang mở.",
            RegistrationStartTime = now.AddHours(-1), RegistrationEndTime = now.AddMinutes(20), StartTime = now.AddMinutes(30), OriginalEndTime = now.AddMinutes(40), CurrentEndTime = now.AddMinutes(40),
            StartingPrice = 80_000_000, StepPrice = 5_000_000, DepositAmount = 16_000_000, Status = AuctionStatus.RegistrationOpen
        },
        new Auction
        {
            PlateNumber = "29A-123.45", ProvinceCode = "29", VehicleType = "Ô tô", Description = "Phiên mẫu đã kết thúc.",
            RegistrationStartTime = now.AddDays(-4), RegistrationEndTime = now.AddDays(-3), StartTime = now.AddDays(-2), OriginalEndTime = now.AddDays(-2).AddMinutes(10), CurrentEndTime = now.AddDays(-2).AddMinutes(12),
            StartingPrice = 40_000_000, StepPrice = 5_000_000, DepositAmount = 8_000_000, Status = AuctionStatus.Closed, WinnerUserId = Guid.Parse("22222222-2222-2222-2222-222222222222"), WinningAmount = 75_000_000, ClosedAt = now.AddDays(-2).AddMinutes(12), ExtensionCount = 4
        }
    };

    db.Auctions.AddRange(samples);
    foreach (var auction in samples)
    {
        QueueCreated(db, auction, CorrelationId.New());
        if (auction.Status == AuctionStatus.Open)
        {
            var opened = new AuctionOpenedEvent(Guid.NewGuid(), "AuctionOpened", now, CorrelationId.New(), auction.AuctionId, auction.StartTime, auction.OriginalEndTime, auction.CurrentEndTime, auction.StartingPrice, auction.StepPrice, auction.ExtensionThresholdSeconds, auction.ExtensionDurationSeconds);
            db.OutboxMessages.Add(new OutboxMessage { EventType = opened.EventType, AggregateId = auction.AuctionId, PayloadJson = JsonSerializer.Serialize(opened) });
        }
        if (auction.Status == AuctionStatus.Closed)
        {
            var winner = new WinnerSelectedEvent(Guid.NewGuid(), "WinnerSelected", now, CorrelationId.New(), auction.AuctionId, auction.WinnerUserId, auction.WinningAmount, auction.ClosedAt ?? now, auction.PlateNumber, auction.DepositAmount, auction.ExtensionCount);
            db.OutboxMessages.Add(new OutboxMessage { EventType = winner.EventType, AggregateId = auction.AuctionId, PayloadJson = JsonSerializer.Serialize(winner) });
        }
    }
    await db.SaveChangesAsync();
}
