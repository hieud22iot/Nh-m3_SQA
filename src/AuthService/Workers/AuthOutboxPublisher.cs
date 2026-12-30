using AuthService.Data;
using BuildingBlocks.Messaging;
using BuildingBlocks.Outbox;
using Microsoft.EntityFrameworkCore;

namespace AuthService.Workers;

public sealed class AuthOutboxPublisher : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IEventBus _eventBus;
    private readonly ILogger<AuthOutboxPublisher> _logger;

    public AuthOutboxPublisher(IServiceScopeFactory scopeFactory, IEventBus eventBus, ILogger<AuthOutboxPublisher> logger)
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
            var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
            var pending = await db.OutboxMessages.Where(x => x.Status == "Pending").OrderBy(x => x.OccurredAt).Take(20).ToListAsync(stoppingToken);
            foreach (var message in pending)
            {
                try
                {
                    var payload = System.Text.Json.JsonSerializer.Deserialize<object>(message.PayloadJson)!;
                    await _eventBus.PublishAsync(OutboxRouting.ToRoutingKey(message.EventType), payload, stoppingToken);
                    message.Status = "Published";
                    message.PublishedAt = DateTimeOffset.UtcNow;
                }
                catch (Exception ex)
                {
                    message.RetryCount++;
                    _logger.LogError(ex, "Cannot publish auth outbox {OutboxId}", message.OutboxId);
                }
            }
            await db.SaveChangesAsync(stoppingToken);
            await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
        }
    }
}
