namespace ReportService.Domain;

public sealed class AuctionStats
{
    public Guid AuctionId { get; set; }
    public string PlateNumber { get; set; } = string.Empty;
    public string ProvinceCode { get; set; } = string.Empty;
    public string VehicleType { get; set; } = string.Empty;
    public string Status { get; set; } = "Draft";
    public DateTimeOffset StartTime { get; set; }
    public DateTimeOffset OriginalEndTime { get; set; }
    public DateTimeOffset CurrentEndTime { get; set; }
    public decimal StartingPrice { get; set; }
    public decimal StepPrice { get; set; }
    public decimal DepositAmount { get; set; }
    public int BidCount { get; set; }
    public decimal? HighestAmount { get; set; }
    public Guid? WinnerUserId { get; set; }
    public decimal? WinningAmount { get; set; }
    public decimal RevenueAmount { get; set; }
    public int ExtensionCount { get; set; }
    public DateTimeOffset LastUpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ProcessedEvent
{
    public Guid EventId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public DateTimeOffset ProcessedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class DailyMetric
{
    public DateTime Date { get; set; }
    public int AuctionsCreated { get; set; }
    public int BidsPlaced { get; set; }
    public int UsersRegistered { get; set; }
    public int PaymentsCompleted { get; set; }
    public decimal RevenueAmount { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
