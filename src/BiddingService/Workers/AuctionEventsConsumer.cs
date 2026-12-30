using System.Text.Json;
using BiddingService.Data;
using BiddingService.Domain;
using BiddingService.Hubs;
using BuildingBlocks.Events;
using BuildingBlocks.Messaging;
using BuildingBlocks.Outbox;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BiddingService.Workers;

public sealed class AuctionEventsConsumer : RabbitMqConsumerBase
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHubContext<AuctionHub> _hub;

    public AuctionEventsConsumer(IOptions<RabbitMqOptions> options, ILogger<AuctionEventsConsumer> logger, IServiceScopeFactory scopeFactory, IHubContext<AuctionHub> hub)
        : base(options, logger)
    {
        _scopeFactory = scopeFactory;
        _hub = hub;
    }

    protected override string QueueName => "bidding-service.auction-events";
    protected override string[] RoutingKeys => new[] { "auction.opened", "auction.closed", "payment.deposit.paid" };

    protected override async Task HandleMessageAsync(string routingKey, string json, CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BiddingDbContext>();

        switch (routingKey)
        {
            case "auction.opened":
            {
                var opened = JsonSerializer.Deserialize<AuctionOpenedEvent>(json)!;
                if (await Seen(db, opened.EventId, cancellationToken)) return;
                var state = await db.AuctionBidStates.SingleOrDefaultAsync(x => x.AuctionId == opened.AuctionId, cancellationToken);
                if (state is null)
                {
                    state = new AuctionBidState { AuctionId = opened.AuctionId };
                    db.AuctionBidStates.Add(state);
                }
                state.Status = "Open";
                state.StartTime = opened.StartTime;
                state.OriginalEndTime = opened.OriginalEndTime;
                state.CurrentEndTime = opened.CurrentEndTime;
                state.StartingPrice = opened.StartingPrice;
                state.StepPrice = opened.StepPrice;
                state.ExtensionThresholdSeconds = opened.ExtensionThresholdSeconds;
                state.ExtensionDurationSeconds = opened.ExtensionDurationSeconds;
                state.ClosedAt = null;
                db.ProcessedEvents.Add(new ProcessedEvent { EventId = opened.EventId, EventType = opened.EventType });
                await db.SaveChangesAsync(cancellationToken);
                await _hub.Clients.Group($"auction:{opened.AuctionId}").SendAsync("AuctionOpened", new { opened.AuctionId, opened.StartTime, currentEndTime = opened.CurrentEndTime, serverTime = DateTimeOffset.UtcNow }, cancellationToken);
                break;
            }
            case "auction.closed":
            {
                var closed = JsonSerializer.Deserialize<AuctionClosedEvent>(json)!;
                if (await Seen(db, closed.EventId, cancellationToken)) return;
                var state = await db.AuctionBidStates.SingleOrDefaultAsync(x => x.AuctionId == closed.AuctionId, cancellationToken);
                if (state is not null && state.Status == "Open")
                {
                    state.Status = "Closed";
                    state.ClosedAt = closed.ClosedAt;
                    var winner = new WinningBidCalculatedEvent(Guid.NewGuid(), "WinningBidCalculated", DateTimeOffset.UtcNow, closed.CorrelationId, closed.AuctionId, state.CurrentWinnerUserId, state.CurrentWinningBidId, state.CurrentHighestBid, closed.ClosedAt, state.ExtensionCount);
                    db.OutboxMessages.Add(new OutboxMessage { EventType = winner.EventType, AggregateId = closed.AuctionId, PayloadJson = JsonSerializer.Serialize(winner) });
                }
                db.ProcessedEvents.Add(new ProcessedEvent { EventId = closed.EventId, EventType = closed.EventType });
                await db.SaveChangesAsync(cancellationToken);
                await _hub.Clients.Group($"auction:{closed.AuctionId}").SendAsync("AuctionClosed", new { closed.AuctionId, closedAt = closed.ClosedAt, reason = closed.Reason, serverTime = DateTimeOffset.UtcNow }, cancellationToken);
                break;
            }
            case "payment.deposit.paid":
            {
                var paid = JsonSerializer.Deserialize<DepositPaidEvent>(json)!;
                if (await Seen(db, paid.EventId, cancellationToken)) return;
                var eligibility = await db.AuctionEligibility.SingleOrDefaultAsync(x => x.AuctionId == paid.AuctionId && x.UserId == paid.UserId, cancellationToken);
                if (eligibility is null)
                {
                    eligibility = new AuctionEligibility { AuctionId = paid.AuctionId, UserId = paid.UserId };
                    db.AuctionEligibility.Add(eligibility);
                }
                eligibility.DepositStatus = "Paid";
                eligibility.EligibleAt = DateTimeOffset.UtcNow;
                db.ProcessedEvents.Add(new ProcessedEvent { EventId = paid.EventId, EventType = paid.EventType });
                await db.SaveChangesAsync(cancellationToken);
                break;
            }
        }
    }

    private static Task<bool> Seen(BiddingDbContext db, Guid eventId, CancellationToken ct) => db.ProcessedEvents.AnyAsync(x => x.EventId == eventId, ct);
}
