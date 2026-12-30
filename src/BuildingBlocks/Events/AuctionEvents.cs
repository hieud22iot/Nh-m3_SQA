namespace BuildingBlocks.Events;


public sealed record UserRegisteredEvent(
    Guid EventId,
    string EventType,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    Guid UserId,
    string FullName,
    string? Email,
    string? PhoneNumber,
    string AuthMethod
) : IntegrationEventBase(EventId, EventType, OccurredAt, CorrelationId);


public sealed record RegistrationEmailOtpRequestedEvent(
    Guid EventId,
    string EventType,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    Guid RegistrationId,
    string FullName,
    string Email,
    string Code,
    DateTimeOffset ExpiresAt
) : IntegrationEventBase(EventId, EventType, OccurredAt, CorrelationId);

public sealed record PasswordResetOtpRequestedEvent(
    Guid EventId,
    string EventType,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    Guid ChallengeId,
    Guid UserId,
    string FullName,
    string Email,
    string Code,
    DateTimeOffset ExpiresAt
) : IntegrationEventBase(EventId, EventType, OccurredAt, CorrelationId);

public sealed record AuctionCreatedEvent(
    Guid EventId,
    string EventType,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    Guid AuctionId,
    string PlateNumber,
    string ProvinceCode,
    string VehicleType,
    DateTimeOffset RegistrationEndTime,
    DateTimeOffset StartTime,
    DateTimeOffset EndTime,
    decimal StartingPrice,
    decimal StepPrice,
    decimal DepositAmount
) : IntegrationEventBase(EventId, EventType, OccurredAt, CorrelationId);

public sealed record AuctionOpenedEvent(
    Guid EventId,
    string EventType,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    Guid AuctionId,
    DateTimeOffset StartTime,
    DateTimeOffset OriginalEndTime,
    DateTimeOffset CurrentEndTime,
    decimal StartingPrice,
    decimal StepPrice,
    int ExtensionThresholdSeconds,
    int ExtensionDurationSeconds
) : IntegrationEventBase(EventId, EventType, OccurredAt, CorrelationId);

public sealed record AuctionExtendedEvent(
    Guid EventId,
    string EventType,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    Guid AuctionId,
    DateTimeOffset PreviousEndTime,
    DateTimeOffset NewEndTime,
    int ExtensionCount,
    Guid TriggerBidId
) : IntegrationEventBase(EventId, EventType, OccurredAt, CorrelationId);

public sealed record AuctionClosedEvent(
    Guid EventId,
    string EventType,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    Guid AuctionId,
    string Reason,
    DateTimeOffset ClosedAt
) : IntegrationEventBase(EventId, EventType, OccurredAt, CorrelationId);

public sealed record AuctionRegistrationCreatedEvent(
    Guid EventId,
    string EventType,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    Guid AuctionId,
    Guid UserId,
    decimal DepositAmount
) : IntegrationEventBase(EventId, EventType, OccurredAt, CorrelationId);

public sealed record DepositPaidEvent(
    Guid EventId,
    string EventType,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    Guid PaymentId,
    Guid AuctionId,
    Guid UserId,
    decimal Amount
) : IntegrationEventBase(EventId, EventType, OccurredAt, CorrelationId);

public sealed record BidPlacedEvent(
    Guid EventId,
    string EventType,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    Guid AuctionId,
    Guid BidId,
    Guid UserId,
    decimal Amount,
    decimal? PreviousHighestAmount,
    DateTimeOffset AcceptedAt,
    DateTimeOffset CurrentEndTime,
    int ExtensionCount
) : IntegrationEventBase(EventId, EventType, OccurredAt, CorrelationId);

public sealed record BidRejectedEvent(
    Guid EventId,
    string EventType,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    Guid AuctionId,
    Guid UserId,
    decimal Amount,
    string Reason
) : IntegrationEventBase(EventId, EventType, OccurredAt, CorrelationId);

public sealed record BidOutbidEvent(
    Guid EventId,
    string EventType,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    Guid AuctionId,
    Guid PreviousUserId,
    Guid NewUserId,
    decimal NewAmount
) : IntegrationEventBase(EventId, EventType, OccurredAt, CorrelationId);

public sealed record WinningBidCalculatedEvent(
    Guid EventId,
    string EventType,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    Guid AuctionId,
    Guid? WinnerUserId,
    Guid? WinningBidId,
    decimal? WinningAmount,
    DateTimeOffset ClosedAt,
    int ExtensionCount
) : IntegrationEventBase(EventId, EventType, OccurredAt, CorrelationId);

public sealed record WinnerSelectedEvent(
    Guid EventId,
    string EventType,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    Guid AuctionId,
    Guid? WinnerUserId,
    decimal? WinningAmount,
    DateTimeOffset ClosedAt,
    string PlateNumber,
    decimal DepositAmount,
    int ExtensionCount
) : IntegrationEventBase(EventId, EventType, OccurredAt, CorrelationId);

public sealed record PaymentCompletedEvent(
    Guid EventId,
    string EventType,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    Guid AuctionId,
    Guid UserId,
    decimal Amount,
    string PaymentType
) : IntegrationEventBase(EventId, EventType, OccurredAt, CorrelationId);

public sealed record RefundCompletedEvent(
    Guid EventId,
    string EventType,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    Guid AuctionId,
    Guid UserId,
    decimal Amount
) : IntegrationEventBase(EventId, EventType, OccurredAt, CorrelationId);
