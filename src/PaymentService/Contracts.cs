namespace PaymentService;

public sealed record JwtOptions
{
    public string Secret { get; init; } = "CHANGE_ME_WITH_A_LONG_RANDOM_SECRET_123456789";
    public string Issuer { get; init; } = "biensovn";
    public string Audience { get; init; } = "biensovn-clients";
}
