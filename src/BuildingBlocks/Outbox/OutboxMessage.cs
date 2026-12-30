namespace BuildingBlocks.Outbox;

public sealed class OutboxMessage
{
    public Guid OutboxId { get; set; } = Guid.NewGuid();
    public string EventType { get; set; } = string.Empty;
    public Guid AggregateId { get; set; }
    public string PayloadJson { get; set; } = string.Empty;
    public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? PublishedAt { get; set; }
    public int RetryCount { get; set; }
    public string Status { get; set; } = "Pending";
}
