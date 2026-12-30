using System.Text.Json;
using AuctionService.Data;
using AuctionService.Domain;
using BuildingBlocks.Events;
using BuildingBlocks.Messaging;
using BuildingBlocks.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AuctionService.Workers;

public sealed class WinningBidCalculatedConsumer : RabbitMqConsumerBase
{
    private readonly IServiceScopeFactory _scopeFactory;

    public WinningBidCalculatedConsumer(IOptions<RabbitMqOptions> options, ILogger<WinningBidCalculatedConsumer> logger, IServiceScopeFactory scopeFactory)
        : base(options, logger) => _scopeFactory = scopeFactory;

    protected override string QueueName => "auction-service.winning-bid-calculated";
    protected override string[] RoutingKeys => new[] { "bid.winner.calculated" };

    protected override async Task HandleMessageAsync(string routingKey, string json, CancellationToken cancellationToken)
    {
        var evt = JsonSerializer.Deserialize<WinningBidCalculatedEvent>(json) ?? throw new InvalidOperationException("Invalid event");
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AuctionDbContext>();
        if (await db.ProcessedEvents.AnyAsync(x => x.EventId == evt.EventId, cancellationToken)) return;

        var auction = await db.Auctions.SingleOrDefaultAsync(x => x.AuctionId == evt.AuctionId, cancellationToken);
        if (auction is null) return;

        auction.Status = AuctionStatus.Closed;
        auction.WinnerUserId = evt.WinnerUserId;
        auction.WinningAmount = evt.WinningAmount;
        auction.ExtensionCount = evt.ExtensionCount;
        auction.ClosedAt = evt.ClosedAt;
        auction.CurrentEndTime = evt.ClosedAt;
        auction.UpdatedAt = DateTimeOffset.UtcNow;

        var winnerSelected = new WinnerSelectedEvent(Guid.NewGuid(), "WinnerSelected", DateTimeOffset.UtcNow, evt.CorrelationId, evt.AuctionId, evt.WinnerUserId, evt.WinningAmount, evt.ClosedAt, auction.PlateNumber, auction.DepositAmount, evt.ExtensionCount);
        db.OutboxMessages.Add(new OutboxMessage { EventType = winnerSelected.EventType, AggregateId = evt.AuctionId, PayloadJson = JsonSerializer.Serialize(winnerSelected) });
        db.ProcessedEvents.Add(new ProcessedEvent { EventId = evt.EventId, EventType = evt.EventType });
        await db.SaveChangesAsync(cancellationToken);
    }
}
