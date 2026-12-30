namespace BuildingBlocks.Outbox;

public static class OutboxRouting
{
    public static string ToRoutingKey(string eventType) => eventType switch
    {
        "UserRegistered" => "user.registered",
        "RegistrationEmailOtpRequested" => "auth.registration.email-otp.requested",
        "PasswordResetOtpRequested" => "auth.password-reset.otp.requested",
        "AuctionCreated" => "auction.created",
        "AuctionOpened" => "auction.opened",
        "AuctionExtended" => "auction.extended",
        "AuctionClosed" => "auction.closed",
        "AuctionRegistrationCreated" => "auction.registration.created",
        "DepositPaid" => "payment.deposit.paid",
        "BidPlaced" => "bid.placed",
        "BidRejected" => "bid.rejected",
        "BidOutbid" => "bid.outbid",
        "WinningBidCalculated" => "bid.winner.calculated",
        "WinnerSelected" => "auction.winner.selected",
        "PaymentCompleted" => "payment.completed",
        "RefundCompleted" => "payment.refund.completed",
        _ => eventType.ToLowerInvariant().Replace("_", ".")
    };
}
