namespace BiddingService;

public sealed record BidRequest(Guid AuctionId, decimal BidAmount);
public sealed record BidResponse(
    Guid BidId,
    Guid AuctionId,
    decimal AcceptedAmount,
    decimal CurrentHighestBid,
    DateTimeOffset ServerTime,
    DateTimeOffset CurrentEndTime,
    bool Extended,
    int ExtensionCount
);
public sealed record JwtOptions
{
    public string Secret { get; init; } = "CHANGE_ME_WITH_A_LONG_RANDOM_SECRET_123456789";
    public string Issuer { get; init; } = "biensovn";
    public string Audience { get; init; } = "biensovn-clients";
}
public sealed record RedisOptions
{
    public string ConnectionString { get; init; } = "redis:6379";
}
