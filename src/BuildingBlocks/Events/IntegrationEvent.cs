namespace BuildingBlocks.Events;

public interface IIntegrationEvent
{
    Guid EventId { get; }
    string EventType { get; }
    DateTimeOffset OccurredAt { get; }
    string CorrelationId { get; }
}

public abstract record IntegrationEventBase(
    Guid EventId,
    string EventType,
    DateTimeOffset OccurredAt,
    string CorrelationId
) : IIntegrationEvent;
