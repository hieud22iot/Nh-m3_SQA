using System.Text.Json;
using AuctionService.Data;
using AuctionService.Domain;
using BuildingBlocks.Events;
using BuildingBlocks.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AuctionService.Workers;

public sealed class AuctionProjectionConsumer : RabbitMqConsumerBase
{
    private readonly IServiceScopeFactory _scopeFactory;

    public AuctionProjectionConsumer(IOptions<RabbitMqOptions> options, ILogger<AuctionProjectionConsumer> logger, IServiceScopeFactory scopeFactory)
        : base(options, logger) => _scopeFactory = scopeFactory;

    protected override string QueueName => "auction-service.projections";
    protected override string[] RoutingKeys => new[] { "auction.extended", "payment.deposit.paid", "payment.completed" };

    protected override async Task HandleMessageAsync(string routingKey, string json, CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AuctionDbContext>();

        if (routingKey == "auction.extended")
        {
            var evt = JsonSerializer.Deserialize<AuctionExtendedEvent>(json)!;
            if (await Seen(db, evt.EventId, cancellationToken)) return;
            var auction = await db.Auctions.SingleOrDefaultAsync(x => x.AuctionId == evt.AuctionId, cancellationToken);
            if (auction is not null)
            {
                auction.CurrentEndTime = evt.NewEndTime;
                auction.ExtensionCount = evt.ExtensionCount;
                auction.UpdatedAt = DateTimeOffset.UtcNow;
            }
            db.ProcessedEvents.Add(new ProcessedEvent { EventId = evt.EventId, EventType = evt.EventType });
        }
        else if (routingKey == "payment.deposit.paid")
        {
            var evt = JsonSerializer.Deserialize<DepositPaidEvent>(json)!;
            if (await Seen(db, evt.EventId, cancellationToken)) return;
            var participant = await db.Participants.SingleOrDefaultAsync(x => x.AuctionId == evt.AuctionId && x.UserId == evt.UserId, cancellationToken);
            if (participant is not null && evt.Amount >= participant.DepositAmount)
            {
                participant.Status = ParticipantStatus.Eligible;
                participant.EligibleAt = DateTimeOffset.UtcNow;
            }
            db.ProcessedEvents.Add(new ProcessedEvent { EventId = evt.EventId, EventType = evt.EventType });
        }
        else if (routingKey == "payment.completed")
        {
            var evt = JsonSerializer.Deserialize<PaymentCompletedEvent>(json)!;
            if (await Seen(db, evt.EventId, cancellationToken)) return;
            var auction = await db.Auctions.SingleOrDefaultAsync(x => x.AuctionId == evt.AuctionId, cancellationToken);
            if (auction is not null && evt.PaymentType == "WinnerSettlement")
            {
                auction.Status = AuctionStatus.Completed;
                auction.UpdatedAt = DateTimeOffset.UtcNow;
            }
            db.ProcessedEvents.Add(new ProcessedEvent { EventId = evt.EventId, EventType = evt.EventType });
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static Task<bool> Seen(AuctionDbContext db, Guid eventId, CancellationToken ct) => db.ProcessedEvents.AnyAsync(x => x.EventId == eventId, ct);
}
