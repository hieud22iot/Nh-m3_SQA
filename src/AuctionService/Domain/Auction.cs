namespace AuctionService.Domain;

public sealed class Auction
{
    public Guid AuctionId { get; set; } = Guid.NewGuid();
    public string PlateNumber { get; set; } = string.Empty;
    public string ProvinceCode { get; set; } = string.Empty;
    public string VehicleType { get; set; } = "Ô tô";
    public string Description { get; set; } = string.Empty;
    public DateTimeOffset RegistrationStartTime { get; set; }
    public DateTimeOffset RegistrationEndTime { get; set; }
    public DateTimeOffset StartTime { get; set; }
    public DateTimeOffset OriginalEndTime { get; set; }
    public DateTimeOffset CurrentEndTime { get; set; }
    public decimal StartingPrice { get; set; }
    public decimal StepPrice { get; set; }
    public decimal DepositAmount { get; set; }
    public int ExtensionThresholdSeconds { get; set; } = 30;
    public int ExtensionDurationSeconds { get; set; } = 30;
    public int ExtensionCount { get; set; }
    public string Status { get; set; } = AuctionStatus.Draft;
    public Guid? WinnerUserId { get; set; }
    public decimal? WinningAmount { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
    public List<AuctionParticipant> Participants { get; set; } = new();
}

public sealed class AuctionParticipant
{
    public Guid AuctionParticipantId { get; set; } = Guid.NewGuid();
    public Guid AuctionId { get; set; }
    public Guid UserId { get; set; }
    public string Status { get; set; } = ParticipantStatus.PendingDeposit;
    public decimal DepositAmount { get; set; }
    public DateTimeOffset RegisteredAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? EligibleAt { get; set; }
}

public static class AuctionStatus
{
    public const string Draft = "Draft";
    public const string RegistrationOpen = "RegistrationOpen";
    public const string Ready = "Ready";
    public const string Open = "Open";
    public const string Closing = "Closing";
    public const string Closed = "Closed";
    public const string Completed = "Completed";
    public const string Cancelled = "Cancelled";
}

public static class ParticipantStatus
{
    public const string PendingDeposit = "PendingDeposit";
    public const string Eligible = "Eligible";
    public const string Cancelled = "Cancelled";
}
