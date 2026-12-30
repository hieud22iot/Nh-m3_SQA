namespace AuctionService;

public sealed record CreateAuctionRequest(
    string PlateNumber,
    string ProvinceCode,
    string VehicleType,
    string? Description,
    DateTimeOffset RegistrationStartTime,
    DateTimeOffset RegistrationEndTime,
    DateTimeOffset StartTime,
    DateTimeOffset EndTime,
    decimal StartingPrice,
    decimal StepPrice,
    decimal DepositAmount,
    bool Publish = true
);

public sealed record UpdateAuctionRequest(
    string PlateNumber,
    string ProvinceCode,
    string VehicleType,
    string? Description,
    DateTimeOffset RegistrationStartTime,
    DateTimeOffset RegistrationEndTime,
    DateTimeOffset StartTime,
    DateTimeOffset EndTime,
    decimal StartingPrice,
    decimal StepPrice,
    decimal DepositAmount
);

public sealed record JwtOptions
{
    public string Secret { get; init; } = "CHANGE_ME_WITH_A_LONG_RANDOM_SECRET_123456789";
    public string Issuer { get; init; } = "biensovn";
    public string Audience { get; init; } = "biensovn-clients";
}
