using System.Text.Json;
using BiddingService.Data;
using BiddingService.Hubs;
using BiddingService.Services;
using BuildingBlocks.Correlation;
using BuildingBlocks.Events;
using BuildingBlocks.Outbox;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace BiddingService.Workers;

public sealed class AuctionCloseScheduler : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly RedisAuctionLock _lock;
    private readonly IHubContext<AuctionHub> _hub;
    private readonly ILogger<AuctionCloseScheduler> _logger;

    public AuctionCloseScheduler(IServiceScopeFactory scopeFactory, RedisAuctionLock @lock, IHubContext<AuctionHub> hub, ILogger<AuctionCloseScheduler> logger)
    {
        _scopeFactory = scopeFactory;
        _lock = @lock;
        _hub = hub;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<BiddingDbContext>();
                var now = DateTimeOffset.UtcNow;
                var ids = await db.AuctionBidStates.AsNoTracking().Where(x => x.Status == "Open" && x.CurrentEndTime <= now).Select(x => x.AuctionId).Take(20).ToListAsync(stoppingToken);

                foreach (var auctionId in ids)
                {
                    await using var handle = await _lock.TryAcquireAsync(auctionId, TimeSpan.FromSeconds(15));
                    if (handle is null) continue;

                    var state = await db.AuctionBidStates.SingleOrDefaultAsync(x => x.AuctionId == auctionId, stoppingToken);
                    var closedAt = DateTimeOffset.UtcNow;
                    if (state is null || state.Status != "Open" || state.CurrentEndTime > closedAt) continue;

                    state.Status = "Closed";
                    state.ClosedAt = closedAt;
                    var evt = new WinningBidCalculatedEvent(Guid.NewGuid(), "WinningBidCalculated", closedAt, CorrelationId.New(), auctionId, state.CurrentWinnerUserId, state.CurrentWinningBidId, state.CurrentHighestBid, closedAt, state.ExtensionCount);
                    db.OutboxMessages.Add(new OutboxMessage { EventType = evt.EventType, AggregateId = auctionId, PayloadJson = JsonSerializer.Serialize(evt) });
                    await db.SaveChangesAsync(stoppingToken);

                    await _hub.Clients.Group($"auction:{auctionId}").SendAsync("AuctionClosed", new { auctionId, closedAt, reason = "TimeExpired", serverTime = closedAt }, stoppingToken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Auction close scheduler iteration failed");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(750), stoppingToken);
        }
    }
}
