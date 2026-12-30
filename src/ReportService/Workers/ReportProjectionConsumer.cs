using System.Text.Json;
using BuildingBlocks.Events;
using BuildingBlocks.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ReportService.Data;
using ReportService.Domain;

namespace ReportService.Workers;

public sealed class ReportProjectionConsumer : RabbitMqConsumerBase
{
    private readonly IServiceScopeFactory _scopeFactory;

    public ReportProjectionConsumer(IOptions<RabbitMqOptions> options, ILogger<ReportProjectionConsumer> logger, IServiceScopeFactory scopeFactory)
        : base(options, logger) => _scopeFactory = scopeFactory;

    protected override string QueueName => "report-service.projections";
    protected override string[] RoutingKeys => new[] { "user.registered", "auction.created", "auction.opened", "auction.extended", "bid.placed", "auction.winner.selected", "payment.completed" };

    protected override async Task HandleMessageAsync(string routingKey, string json, CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ReportDbContext>();

        if (routingKey == "user.registered")
        {
            var evt = JsonSerializer.Deserialize<UserRegisteredEvent>(json)!;
            if (await Seen(db, evt.EventId, cancellationToken)) return;
            var metric = await GetMetric(db, evt.OccurredAt, cancellationToken);
            metric.UsersRegistered++;
            db.ProcessedEvents.Add(new ProcessedEvent { EventId = evt.EventId, EventType = evt.EventType });
        }
        else if (routingKey == "auction.created")
        {
            var evt = JsonSerializer.Deserialize<AuctionCreatedEvent>(json)!;
            if (await Seen(db, evt.EventId, cancellationToken)) return;
            var stat = await db.AuctionStats.SingleOrDefaultAsync(x => x.AuctionId == evt.AuctionId, cancellationToken);
            if (stat is null)
            {
                stat = new AuctionStats { AuctionId = evt.AuctionId };
                db.AuctionStats.Add(stat);
            }
            stat.PlateNumber = evt.PlateNumber;
            stat.ProvinceCode = evt.ProvinceCode;
            stat.VehicleType = evt.VehicleType;
            stat.Status = "RegistrationOpen";
            stat.StartTime = evt.StartTime;
            stat.OriginalEndTime = evt.EndTime;
            stat.CurrentEndTime = evt.EndTime;
            stat.StartingPrice = evt.StartingPrice;
            stat.StepPrice = evt.StepPrice;
            stat.DepositAmount = evt.DepositAmount;
            stat.LastUpdatedAt = DateTimeOffset.UtcNow;
            var metric = await GetMetric(db, evt.OccurredAt, cancellationToken);
            metric.AuctionsCreated++;
            db.ProcessedEvents.Add(new ProcessedEvent { EventId = evt.EventId, EventType = evt.EventType });
        }
        else if (routingKey == "auction.opened")
        {
            var evt = JsonSerializer.Deserialize<AuctionOpenedEvent>(json)!;
            if (await Seen(db, evt.EventId, cancellationToken)) return;
            var stat = await db.AuctionStats.SingleOrDefaultAsync(x => x.AuctionId == evt.AuctionId, cancellationToken);
            if (stat is not null)
            {
                stat.Status = "Open";
                stat.CurrentEndTime = evt.CurrentEndTime;
                stat.LastUpdatedAt = DateTimeOffset.UtcNow;
            }
            db.ProcessedEvents.Add(new ProcessedEvent { EventId = evt.EventId, EventType = evt.EventType });
        }
        else if (routingKey == "auction.extended")
        {
            var evt = JsonSerializer.Deserialize<AuctionExtendedEvent>(json)!;
            if (await Seen(db, evt.EventId, cancellationToken)) return;
            var stat = await db.AuctionStats.SingleOrDefaultAsync(x => x.AuctionId == evt.AuctionId, cancellationToken);
            if (stat is not null)
            {
                stat.CurrentEndTime = evt.NewEndTime;
                stat.ExtensionCount = evt.ExtensionCount;
                stat.LastUpdatedAt = DateTimeOffset.UtcNow;
            }
            db.ProcessedEvents.Add(new ProcessedEvent { EventId = evt.EventId, EventType = evt.EventType });
        }
        else if (routingKey == "bid.placed")
        {
            var evt = JsonSerializer.Deserialize<BidPlacedEvent>(json)!;
            if (await Seen(db, evt.EventId, cancellationToken)) return;
            var stat = await db.AuctionStats.SingleOrDefaultAsync(x => x.AuctionId == evt.AuctionId, cancellationToken);
            if (stat is not null)
            {
                stat.BidCount++;
                stat.HighestAmount = evt.Amount;
                stat.CurrentEndTime = evt.CurrentEndTime;
                stat.ExtensionCount = evt.ExtensionCount;
                stat.LastUpdatedAt = DateTimeOffset.UtcNow;
            }
            var metric = await GetMetric(db, evt.OccurredAt, cancellationToken);
            metric.BidsPlaced++;
            db.ProcessedEvents.Add(new ProcessedEvent { EventId = evt.EventId, EventType = evt.EventType });
        }
        else if (routingKey == "auction.winner.selected")
        {
            var evt = JsonSerializer.Deserialize<WinnerSelectedEvent>(json)!;
            if (await Seen(db, evt.EventId, cancellationToken)) return;
            var stat = await db.AuctionStats.SingleOrDefaultAsync(x => x.AuctionId == evt.AuctionId, cancellationToken);
            if (stat is not null)
            {
                stat.Status = "Closed";
                stat.WinnerUserId = evt.WinnerUserId;
                stat.WinningAmount = evt.WinningAmount;
                stat.CurrentEndTime = evt.ClosedAt;
                stat.LastUpdatedAt = DateTimeOffset.UtcNow;
            }
            db.ProcessedEvents.Add(new ProcessedEvent { EventId = evt.EventId, EventType = evt.EventType });
        }
        else if (routingKey == "payment.completed")
        {
            var evt = JsonSerializer.Deserialize<PaymentCompletedEvent>(json)!;
            if (await Seen(db, evt.EventId, cancellationToken)) return;
            var stat = await db.AuctionStats.SingleOrDefaultAsync(x => x.AuctionId == evt.AuctionId, cancellationToken);
            if (stat is not null)
            {
                stat.Status = "Completed";
                stat.RevenueAmount += evt.Amount;
                stat.LastUpdatedAt = DateTimeOffset.UtcNow;
            }
            var metric = await GetMetric(db, evt.OccurredAt, cancellationToken);
            metric.PaymentsCompleted++;
            metric.RevenueAmount += evt.Amount;
            db.ProcessedEvents.Add(new ProcessedEvent { EventId = evt.EventId, EventType = evt.EventType });
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static async Task<DailyMetric> GetMetric(ReportDbContext db, DateTimeOffset occurredAt, CancellationToken ct)
    {
        var date = occurredAt.UtcDateTime.Date;
        var metric = await db.DailyMetrics.SingleOrDefaultAsync(x => x.Date == date, ct);
        if (metric is null)
        {
            metric = new DailyMetric { Date = date };
            db.DailyMetrics.Add(metric);
        }
        metric.UpdatedAt = DateTimeOffset.UtcNow;
        return metric;
    }

    private static Task<bool> Seen(ReportDbContext db, Guid eventId, CancellationToken ct) => db.ProcessedEvents.AnyAsync(x => x.EventId == eventId, ct);
}
