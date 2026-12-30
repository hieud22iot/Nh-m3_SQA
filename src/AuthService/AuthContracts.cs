namespace AuthService;

public sealed record RegisterRequest(string FullName, string Email, string Password);
public sealed record LoginRequest(string Email, string Password);
public sealed record GoogleLoginRequest(string Credential);
public sealed record RequestPhoneOtpRequest(string PhoneNumber);
public sealed record VerifyPhoneOtpRequest(string PhoneNumber, string Code, string? FullName, string? Email);
public sealed record FirebaseLoginRequest(string IdToken, string? FullName = null, string? Email = null);
public sealed record UpdateUserAdminRequest(string? Role = null, bool? IsActive = null, string? Reason = null);

public sealed record StartRegistrationRequest(
    string FullName,
    string Email,
    string PhoneNumber,
    string Password,
    bool AcceptedTerms,
    string PhoneProvider = "Server");

public sealed record VerifyRegistrationRequest(
    Guid RegistrationId,
    string EmailCode,
    string? PhoneCode = null,
    string? FirebasePhoneIdToken = null);

public sealed record ResendRegistrationOtpRequest(string Channel);
public sealed record ForgotPasswordRequest(string Email);
public sealed record ResetPasswordRequest(Guid ChallengeId, string Code, string NewPassword);
public sealed record AdminUserCommandRequest(string? Reason = null);

public sealed record AuthResponse(
    Guid UserId,
    string FullName,
    string? Email,
    string? PhoneNumber,
    string Role,
    bool EmailVerified,
    bool PhoneVerified,
    string AuthMethod,
    string AccessToken);

public sealed record JwtOptions
{
    public string Secret { get; init; } = "CHANGE_ME_WITH_A_LONG_RANDOM_SECRET_123456789";
    public string Issuer { get; init; } = "biensovn";
    public string Audience { get; init; } = "biensovn-clients";
}

public sealed record GoogleAuthOptions
{
    public bool Enabled { get; init; }
    public string ClientId { get; init; } = string.Empty;
}

public sealed record PhoneOtpOptions
{
    public bool Enabled { get; init; } = true;
    public string Mode { get; init; } = "Mock";
    public bool ExposeDemoCode { get; init; } = true;
    public int ExpirationMinutes { get; init; } = 5;
    public int ResendCooldownSeconds { get; init; } = 45;
    public int MaxAttempts { get; init; } = 5;
    public string TwilioAccountSid { get; init; } = string.Empty;
    public string TwilioAuthToken { get; init; } = string.Empty;
    public string TwilioVerifyServiceSid { get; init; } = string.Empty;
}

public sealed record RegistrationVerificationOptions
{
    public int ExpirationMinutes { get; init; } = 10;
    public int ResendCooldownSeconds { get; init; } = 45;
    public int MaxAttempts { get; init; } = 5;
    public bool ExposeDemoCodes { get; init; } = true;
}

public sealed record FirebaseAuthOptions
{
    public bool Enabled { get; init; }
    public bool GoogleEnabled { get; init; } = true;
    public bool PhoneEnabled { get; init; } = true;
    public string ProjectId { get; init; } = string.Empty;
    public string CredentialPath { get; init; } = "/run/secrets/firebase-service-account.json";
    public bool UseEmulator { get; init; }
    public string EmulatorHost { get; init; } = "host.docker.internal:9099";
    public string WebApiKey { get; init; } = string.Empty;
    public string WebAuthDomain { get; init; } = string.Empty;
    public string WebAppId { get; init; } = string.Empty;
    public string WebMessagingSenderId { get; init; } = string.Empty;
    public string WebStorageBucket { get; init; } = string.Empty;
    public string WebEmulatorUrl { get; init; } = "http://127.0.0.1:9099";
}

public sealed record InternalApiOptions
{
    public string Key { get; init; } = "CHANGE_INTERNAL_KEY";
}
