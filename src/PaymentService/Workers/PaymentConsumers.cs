using System.Text.Json;
using BuildingBlocks.Events;
using BuildingBlocks.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PaymentService.Data;
using PaymentService.Domain;

namespace PaymentService.Workers;

public sealed class PaymentConsumers : RabbitMqConsumerBase
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PaymentConsumers(IOptions<RabbitMqOptions> options, ILogger<PaymentConsumers> logger, IServiceScopeFactory scopeFactory)
        : base(options, logger) => _scopeFactory = scopeFactory;

    protected override string QueueName => "payment-service.events";
    protected override string[] RoutingKeys => new[] { "auction.registration.created", "auction.winner.selected" };

    protected override async Task HandleMessageAsync(string routingKey, string json, CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();

        if (routingKey == "auction.registration.created")
        {
            var evt = JsonSerializer.Deserialize<AuctionRegistrationCreatedEvent>(json)!;
            if (await Seen(db, evt.EventId, cancellationToken)) return;
            if (!await db.Deposits.AnyAsync(x => x.AuctionId == evt.AuctionId && x.UserId == evt.UserId, cancellationToken))
                db.Deposits.Add(new Deposit { AuctionId = evt.AuctionId, UserId = evt.UserId, Amount = evt.DepositAmount });
            db.ProcessedEvents.Add(new ProcessedEvent { EventId = evt.EventId, EventType = evt.EventType });
        }
        else if (routingKey == "auction.winner.selected")
        {
            var evt = JsonSerializer.Deserialize<WinnerSelectedEvent>(json)!;
            if (await Seen(db, evt.EventId, cancellationToken)) return;

            var paidDeposits = await db.Deposits.Where(x => x.AuctionId == evt.AuctionId && x.Status == "Paid").ToListAsync(cancellationToken);
            if (evt.WinnerUserId.HasValue && evt.WinningAmount.HasValue)
            {
                var winnerDeposit = paidDeposits.FirstOrDefault(x => x.UserId == evt.WinnerUserId.Value)?.Amount ?? 0;
                if (!await db.Settlements.AnyAsync(x => x.AuctionId == evt.AuctionId, cancellationToken))
                {
                    db.Settlements.Add(new Settlement
                    {
                        AuctionId = evt.AuctionId,
                        WinnerUserId = evt.WinnerUserId.Value,
                        WinningAmount = evt.WinningAmount.Value,
                        DepositDeducted = winnerDeposit,
                        AmountDue = Math.Max(0, evt.WinningAmount.Value - winnerDeposit)
                    });
                }
            }

            foreach (var deposit in paidDeposits.Where(x => !evt.WinnerUserId.HasValue || x.UserId != evt.WinnerUserId.Value))
            {
                if (!await db.Refunds.AnyAsync(x => x.AuctionId == evt.AuctionId && x.UserId == deposit.UserId, cancellationToken))
                    db.Refunds.Add(new Refund { AuctionId = evt.AuctionId, UserId = deposit.UserId, Amount = deposit.Amount });
            }

            db.ProcessedEvents.Add(new ProcessedEvent { EventId = evt.EventId, EventType = evt.EventType });
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static Task<bool> Seen(PaymentDbContext db, Guid eventId, CancellationToken ct) => db.ProcessedEvents.AnyAsync(x => x.EventId == eventId, ct);
}
