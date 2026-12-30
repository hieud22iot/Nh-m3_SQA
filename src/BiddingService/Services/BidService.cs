using System.Security.Claims;
using System.Text.Json;
using BiddingService.Data;
using BiddingService.Domain;
using BiddingService.Hubs;
using BuildingBlocks.Events;
using BuildingBlocks.Outbox;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace BiddingService.Services;

public sealed class BidService
{
    private readonly BiddingDbContext _db;
    private readonly RedisAuctionLock _lock;
    private readonly IHubContext<AuctionHub> _hub;

    public BidService(BiddingDbContext db, RedisAuctionLock @lock, IHubContext<AuctionHub> hub)
    {
        _db = db;
        _lock = @lock;
        _hub = hub;
    }

    public async Task<IResult> PlaceBidAsync(BidRequest req, ClaimsPrincipal principal, string idempotencyKey, string correlationId, CancellationToken ct)
    {
        if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Results.Unauthorized();
        if (req.AuctionId == Guid.Empty || req.BidAmount <= 0) return Results.BadRequest(new { code = "InvalidBid", message = "Thông tin đặt giá không hợp lệ." });
        if (string.IsNullOrWhiteSpace(idempotencyKey)) return Results.BadRequest(new { code = "MissingIdempotencyKey", message = "Thiếu mã chống gửi trùng." });
        if (idempotencyKey.Length > 150) return Results.BadRequest(new { code = "IdempotencyKeyTooLong", message = "Mã chống gửi trùng tối đa 150 ký tự." });

        var existing = await _db.Bids.AsNoTracking().SingleOrDefaultAsync(x => x.AuctionId == req.AuctionId && x.UserId == userId && x.IdempotencyKey == idempotencyKey, ct);
        if (existing is not null)
        {
            if (existing.Amount != req.BidAmount)
                return Results.Json(new { code = "IdempotencyKeyReused", message = "Mã yêu cầu đã được dùng cho một mức giá khác." }, statusCode: StatusCodes.Status409Conflict);
            return Replay(existing);
        }

        var eligible = await _db.AuctionEligibility.AsNoTracking().AnyAsync(x => x.AuctionId == req.AuctionId && x.UserId == userId && x.DepositStatus == "Paid", ct);
        if (!eligible)
        {
            await PersistRejectedAsync(req, userId, idempotencyKey, correlationId, "DepositNotPaid", StatusCodes.Status403Forbidden, null, 0, ct);
            return Results.Json(new { code = "DepositNotPaid", message = "Bạn cần đăng ký và xác nhận tiền đặt trước trước khi trả giá." }, statusCode: StatusCodes.Status403Forbidden);
        }

        await using var auctionLock = await _lock.TryAcquireAsync(req.AuctionId, TimeSpan.FromSeconds(15));
        if (auctionLock is null)
            return Results.Json(new { code = "AuctionBusy", message = "Có một mức giá khác đang được xử lý. Vui lòng thử lại." }, statusCode: StatusCodes.Status409Conflict);

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        var state = await _db.AuctionBidStates.SingleOrDefaultAsync(x => x.AuctionId == req.AuctionId, ct);
        if (state is null)
            return Results.Json(new { code = "AuctionNotReady", message = "Phiên đấu giá chưa sẵn sàng." }, statusCode: StatusCodes.Status409Conflict);

        var now = DateTimeOffset.UtcNow;
        if (state.Status != "Open")
        {
            await PersistRejectedAsync(req, userId, idempotencyKey, correlationId, "AuctionNotOpen", StatusCodes.Status409Conflict, state.CurrentEndTime, state.ExtensionCount, ct);
            await tx.CommitAsync(ct);
            return Results.Json(new { code = "AuctionNotOpen", message = "Phiên đấu giá hiện không mở." }, statusCode: StatusCodes.Status409Conflict);
        }
        if (now < state.StartTime)
        {
            await PersistRejectedAsync(req, userId, idempotencyKey, correlationId, "AuctionNotStarted", StatusCodes.Status409Conflict, state.CurrentEndTime, state.ExtensionCount, ct);
            await tx.CommitAsync(ct);
            return Results.Json(new { code = "AuctionNotStarted", message = "Phiên đấu giá chưa đến giờ bắt đầu." }, statusCode: StatusCodes.Status409Conflict);
        }
        if (now >= state.CurrentEndTime)
        {
            await PersistRejectedAsync(req, userId, idempotencyKey, correlationId, "AuctionClosed", StatusCodes.Status409Conflict, state.CurrentEndTime, state.ExtensionCount, ct);
            await tx.CommitAsync(ct);
            return Results.Json(new { code = "AuctionClosed", message = "Phiên đấu giá đã kết thúc." }, statusCode: StatusCodes.Status409Conflict);
        }

        var minimum = state.CurrentHighestBid.HasValue ? state.CurrentHighestBid.Value + state.StepPrice : state.StartingPrice;
        if (req.BidAmount < minimum)
        {
            await PersistRejectedAsync(req, userId, idempotencyKey, correlationId, $"BidTooLow:{minimum}", StatusCodes.Status409Conflict, state.CurrentEndTime, state.ExtensionCount, ct);
            await tx.CommitAsync(ct);
            return Results.Json(new { code = "BidTooLow", message = $"Mức giá tối thiểu là {minimum:N0} đồng.", minimum }, statusCode: StatusCodes.Status409Conflict);
        }

        var previousUserId = state.CurrentWinnerUserId;
        var previousAmount = state.CurrentHighestBid;
        var previousEndTime = state.CurrentEndTime;
        var bid = new Bid
        {
            AuctionId = req.AuctionId,
            UserId = userId,
            Amount = req.BidAmount,
            BidTime = now,
            IdempotencyKey = idempotencyKey,
            Status = "Accepted",
            ResultStatusCode = StatusCodes.Status201Created
        };

        state.CurrentHighestBid = req.BidAmount;
        state.CurrentWinnerUserId = userId;
        state.CurrentWinningBidId = bid.BidId;
        state.LastBidTime = now;

        var extended = state.CurrentEndTime - now <= TimeSpan.FromSeconds(state.ExtensionThresholdSeconds);
        if (extended)
        {
            state.CurrentEndTime = now.AddSeconds(state.ExtensionDurationSeconds);
            state.ExtensionCount++;
        }

        bid.ResultEndTime = state.CurrentEndTime;
        bid.ResultExtensionCount = state.ExtensionCount;
        _db.Bids.Add(bid);

        var placed = new BidPlacedEvent(Guid.NewGuid(), "BidPlaced", now, correlationId, req.AuctionId, bid.BidId, userId, req.BidAmount, previousAmount, now, state.CurrentEndTime, state.ExtensionCount);
        _db.OutboxMessages.Add(new OutboxMessage { EventType = placed.EventType, AggregateId = req.AuctionId, PayloadJson = JsonSerializer.Serialize(placed) });

        if (previousUserId.HasValue && previousUserId.Value != userId)
        {
            var outbid = new BidOutbidEvent(Guid.NewGuid(), "BidOutbid", now, correlationId, req.AuctionId, previousUserId.Value, userId, req.BidAmount);
            _db.OutboxMessages.Add(new OutboxMessage { EventType = outbid.EventType, AggregateId = req.AuctionId, PayloadJson = JsonSerializer.Serialize(outbid) });
        }

        if (extended)
        {
            var extension = new AuctionExtendedEvent(Guid.NewGuid(), "AuctionExtended", now, correlationId, req.AuctionId, previousEndTime, state.CurrentEndTime, state.ExtensionCount, bid.BidId);
            _db.OutboxMessages.Add(new OutboxMessage { EventType = extension.EventType, AggregateId = req.AuctionId, PayloadJson = JsonSerializer.Serialize(extension) });
        }

        try
        {
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync(ct);
            return Results.Json(new { code = "BidConflict", message = "Trạng thái phiên vừa thay đổi. Vui lòng tải lại và thử lại." }, statusCode: StatusCodes.Status409Conflict);
        }

        var publicPayload = new
        {
            auctionId = req.AuctionId,
            bidId = bid.BidId,
            bidderCode = MaskUser(userId),
            amount = req.BidAmount,
            currentEndTime = state.CurrentEndTime,
            extensionCount = state.ExtensionCount,
            serverTime = now
        };
        await _hub.Clients.Group($"auction:{req.AuctionId}").SendAsync("HighestBidChanged", publicPayload, ct);
        if (extended)
        {
            await _hub.Clients.Group($"auction:{req.AuctionId}").SendAsync("AuctionExtended", new
            {
                auctionId = req.AuctionId,
                previousEndTime,
                newEndTime = state.CurrentEndTime,
                extensionCount = state.ExtensionCount,
                serverTime = now
            }, ct);
        }

        return Results.Created($"/bids/{bid.BidId}", new BidResponse(bid.BidId, req.AuctionId, req.BidAmount, req.BidAmount, now, state.CurrentEndTime, extended, state.ExtensionCount));
    }

    private IResult Replay(Bid existing)
    {
        if (existing.Status == "Accepted")
        {
            var endTime = existing.ResultEndTime ?? existing.BidTime;
            return Results.Ok(new BidResponse(existing.BidId, existing.AuctionId, existing.Amount, existing.Amount, existing.BidTime, endTime, false, existing.ResultExtensionCount));
        }

        var code = existing.RejectReason?.Split(':')[0] ?? "BidRejected";
        var message = code switch
        {
            "DepositNotPaid" => "Bạn chưa xác nhận tiền đặt trước.",
            "AuctionNotStarted" => "Phiên đấu giá chưa bắt đầu.",
            "AuctionClosed" => "Phiên đấu giá đã kết thúc.",
            "AuctionNotOpen" => "Phiên đấu giá hiện không mở.",
            "BidTooLow" => "Mức giá không đạt mức tối thiểu.",
            _ => "Mức giá đã bị từ chối."
        };
        return Results.Json(new { code, message, replayed = true }, statusCode: existing.ResultStatusCode);
    }

    private async Task PersistRejectedAsync(BidRequest req, Guid userId, string key, string correlationId, string reason, int statusCode, DateTimeOffset? endTime, int extensionCount, CancellationToken ct)
    {
        var bid = new Bid
        {
            AuctionId = req.AuctionId,
            UserId = userId,
            Amount = req.BidAmount,
            IdempotencyKey = key,
            Status = "Rejected",
            RejectReason = reason,
            ResultStatusCode = statusCode,
            ResultEndTime = endTime,
            ResultExtensionCount = extensionCount
        };
        _db.Bids.Add(bid);
        var evt = new BidRejectedEvent(Guid.NewGuid(), "BidRejected", DateTimeOffset.UtcNow, correlationId, req.AuctionId, userId, req.BidAmount, reason);
        _db.OutboxMessages.Add(new OutboxMessage { EventType = evt.EventType, AggregateId = req.AuctionId, PayloadJson = JsonSerializer.Serialize(evt) });
        await _db.SaveChangesAsync(ct);
    }

    private static string MaskUser(Guid id) => $"NĐG-{id.ToString("N")[..6].ToUpperInvariant()}";
}
