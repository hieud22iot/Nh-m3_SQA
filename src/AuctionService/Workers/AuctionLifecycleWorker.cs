using System.Text.Json;
using AuctionService.Data;
using AuctionService.Domain;
using BuildingBlocks.Correlation;
using BuildingBlocks.Events;
using BuildingBlocks.Outbox;
using Microsoft.EntityFrameworkCore;

namespace AuctionService.Workers;

public sealed class AuctionLifecycleWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<AuctionLifecycleWorker> _logger;

    public AuctionLifecycleWorker(IServiceScopeFactory scopeFactory, ILogger<AuctionLifecycleWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AuctionDbContext>();
                var now = DateTimeOffset.UtcNow;

                var ready = await db.Auctions.Where(x => x.Status == AuctionStatus.RegistrationOpen && x.RegistrationEndTime <= now && x.StartTime > now).ToListAsync(stoppingToken);
                foreach (var auction in ready) auction.Status = AuctionStatus.Ready;

                var toOpen = await db.Auctions.Where(x => (x.Status == AuctionStatus.RegistrationOpen || x.Status == AuctionStatus.Ready) && x.StartTime <= now && x.CurrentEndTime > now).ToListAsync(stoppingToken);
                foreach (var auction in toOpen)
                {
                    auction.Status = AuctionStatus.Open;
                    auction.UpdatedAt = now;
                    var evt = new AuctionOpenedEvent(Guid.NewGuid(), "AuctionOpened", now, CorrelationId.New(), auction.AuctionId, auction.StartTime, auction.OriginalEndTime, auction.CurrentEndTime, auction.StartingPrice, auction.StepPrice, auction.ExtensionThresholdSeconds, auction.ExtensionDurationSeconds);
                    db.OutboxMessages.Add(new OutboxMessage { EventType = evt.EventType, AggregateId = auction.AuctionId, PayloadJson = JsonSerializer.Serialize(evt) });
                }

                if (ready.Count > 0 || toOpen.Count > 0) await db.SaveChangesAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Auction lifecycle iteration failed");
            }

            await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
        }
    }
}
