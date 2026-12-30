using Microsoft.AspNetCore.SignalR;

namespace BiddingService.Hubs;

public sealed class AuctionHub : Hub
{
    public Task JoinAuction(string auctionId)
    {
        if (!Guid.TryParse(auctionId, out _)) throw new HubException("Auction id is invalid.");
        return Groups.AddToGroupAsync(Context.ConnectionId, $"auction:{auctionId}");
    }

    public Task LeaveAuction(string auctionId) => Groups.RemoveFromGroupAsync(Context.ConnectionId, $"auction:{auctionId}");
}
