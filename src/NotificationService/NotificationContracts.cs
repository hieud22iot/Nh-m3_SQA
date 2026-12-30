namespace NotificationService;

public sealed record JwtOptions
{
    public string Secret { get; init; } = "CHANGE_ME_WITH_A_LONG_RANDOM_SECRET_123456789";
    public string Issuer { get; init; } = "biensovn";
    public string Audience { get; init; } = "biensovn-clients";
}

public sealed record EmailOptions
{
    public bool Enabled { get; init; } = true;
    public string Mode { get; init; } = "Log";
    public string Host { get; init; } = "smtp.gmail.com";
    public int Port { get; init; } = 587;
    public bool EnableSsl { get; init; } = true;
    public string FromAddress { get; init; } = "biensovn.demo@gmail.com";
    public string FromName { get; init; } = "BIỂN SỐ VN";
    public string Username { get; init; } = string.Empty;
    public string Password { get; init; } = string.Empty;
}

public sealed record AuthServiceOptions
{
    public string BaseUrl { get; init; } = "http://auth-service:8080";
    public string InternalKey { get; init; } = "CHANGE_INTERNAL_KEY";
}
