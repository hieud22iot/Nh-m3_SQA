namespace BiddingService.Domain;

public sealed class AuctionBidState
{
    public Guid AuctionId { get; set; }
    public decimal? CurrentHighestBid { get; set; }
    public Guid? CurrentWinnerUserId { get; set; }
    public Guid? CurrentWinningBidId { get; set; }
    public DateTimeOffset? LastBidTime { get; set; }
    public string Status { get; set; } = "Draft";
    public DateTimeOffset StartTime { get; set; }
    public DateTimeOffset OriginalEndTime { get; set; }
    public DateTimeOffset CurrentEndTime { get; set; }
    public decimal StartingPrice { get; set; }
    public decimal StepPrice { get; set; }
    public int ExtensionThresholdSeconds { get; set; } = 30;
    public int ExtensionDurationSeconds { get; set; } = 30;
    public int ExtensionCount { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}

public sealed class Bid
{
    public Guid BidId { get; set; } = Guid.NewGuid();
    public Guid AuctionId { get; set; }
    public Guid UserId { get; set; }
    public decimal Amount { get; set; }
    public DateTimeOffset BidTime { get; set; } = DateTimeOffset.UtcNow;
    public string IdempotencyKey { get; set; } = string.Empty;
    public string Status { get; set; } = "Accepted";
    public string? RejectReason { get; set; }
    public int ResultStatusCode { get; set; } = 201;
    public DateTimeOffset? ResultEndTime { get; set; }
    public int ResultExtensionCount { get; set; }
}

public sealed class AuctionEligibility
{
    public Guid AuctionId { get; set; }
    public Guid UserId { get; set; }
    public string DepositStatus { get; set; } = "Pending";
    public DateTimeOffset? EligibleAt { get; set; }
}

public sealed class ProcessedEvent
{
    public Guid EventId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public DateTimeOffset ProcessedAt { get; set; } = DateTimeOffset.UtcNow;
}
