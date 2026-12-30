using AuctionService.Data;
using BuildingBlocks.Messaging;
using BuildingBlocks.Outbox;
using Microsoft.EntityFrameworkCore;

namespace AuctionService.Workers;

public sealed class AuctionOutboxPublisher : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IEventBus _eventBus;
    private readonly ILogger<AuctionOutboxPublisher> _logger;

    public AuctionOutboxPublisher(IServiceScopeFactory scopeFactory, IEventBus eventBus, ILogger<AuctionOutboxPublisher> logger)
    {
        _scopeFactory = scopeFactory;
        _eventBus = eventBus;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AuctionDbContext>();
            var pending = await db.OutboxMessages
                .Where(x => x.Status == "Pending")
                .OrderBy(x => x.OccurredAt)
                .Take(20)
                .ToListAsync(stoppingToken);

            foreach (var msg in pending)
            {
                try
                {
                    await _eventBus.PublishAsync(OutboxRouting.ToRoutingKey(msg.EventType), System.Text.Json.JsonSerializer.Deserialize<object>(msg.PayloadJson)!, stoppingToken);
                    msg.Status = "Published";
                    msg.PublishedAt = DateTimeOffset.UtcNow;
                }
                catch (Exception ex)
                {
                    msg.RetryCount++;
                    _logger.LogError(ex, "Failed to publish outbox {OutboxId}", msg.OutboxId);
                }
            }
            await db.SaveChangesAsync(stoppingToken);
            await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
        }
    }
}
