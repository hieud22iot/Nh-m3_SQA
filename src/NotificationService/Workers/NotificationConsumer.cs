using System.Text.Json;
using BuildingBlocks.Events;
using BuildingBlocks.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NotificationService.Data;
using NotificationService.Domain;
using NotificationService.Services;

namespace NotificationService.Workers;

public sealed class NotificationConsumer : RabbitMqConsumerBase
{
    private readonly IServiceScopeFactory _scopeFactory;

    public NotificationConsumer(IOptions<RabbitMqOptions> options, ILogger<NotificationConsumer> logger, IServiceScopeFactory scopeFactory)
        : base(options, logger) => _scopeFactory = scopeFactory;

    protected override string QueueName => "notification-service.events";
    protected override string[] RoutingKeys => new[]
    {
        "user.registered",
        "auth.registration.email-otp.requested",
        "auth.password-reset.otp.requested",
        "bid.placed",
        "bid.outbid",
        "payment.deposit.paid",
        "auction.winner.selected",
        "payment.completed",
        "payment.refund.completed"
    };

    protected override async Task HandleMessageAsync(string routingKey, string json, CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NotificationDbContext>();

        switch (routingKey)
        {
            case "user.registered":
            {
                var evt = JsonSerializer.Deserialize<UserRegisteredEvent>(json)!;
                if (await Seen(db, evt.EventId, cancellationToken)) return;
                Add(db, evt.UserId, null, evt.EventType, "Tạo tài khoản thành công", $"Xin chào {evt.FullName}. Tài khoản của bạn đã sẵn sàng.");
                if (!string.IsNullOrWhiteSpace(evt.Email))
                {
                    var template = EmailTemplates.Welcome(evt.FullName, evt.Email, evt.AuthMethod, evt.OccurredAt);
                    QueueEmail(db, evt.EventId, evt.UserId, null, evt.Email, evt.FullName, "Welcome", template);
                }
                db.ProcessedEvents.Add(new ProcessedEvent { EventId = evt.EventId, EventType = evt.EventType });
                break;
            }
            case "auth.registration.email-otp.requested":
            {
                var evt = JsonSerializer.Deserialize<RegistrationEmailOtpRequestedEvent>(json)!;
                if (await Seen(db, evt.EventId, cancellationToken)) return;
                var template = EmailTemplates.RegistrationOtp(evt.FullName, evt.Email, evt.Code, evt.ExpiresAt);
                QueueEmail(db, evt.EventId, null, null, evt.Email, evt.FullName, "RegistrationOtp", template);
                db.ProcessedEvents.Add(new ProcessedEvent { EventId = evt.EventId, EventType = evt.EventType });
                break;
            }
            case "auth.password-reset.otp.requested":
            {
                var evt = JsonSerializer.Deserialize<PasswordResetOtpRequestedEvent>(json)!;
                if (await Seen(db, evt.EventId, cancellationToken)) return;
                var template = EmailTemplates.PasswordResetOtp(evt.FullName, evt.Email, evt.Code, evt.ExpiresAt);
                QueueEmail(db, evt.EventId, evt.UserId, null, evt.Email, evt.FullName, "PasswordResetOtp", template);
                db.ProcessedEvents.Add(new ProcessedEvent { EventId = evt.EventId, EventType = evt.EventType });
                break;
            }
            case "bid.placed":
            {
                var evt = JsonSerializer.Deserialize<BidPlacedEvent>(json)!;
                if (await Seen(db, evt.EventId, cancellationToken)) return;
                Add(db, evt.UserId, evt.AuctionId, evt.EventType, "Đặt giá thành công", $"Mức giá {evt.Amount:N0} đồng đã được ghi nhận.");
                db.ProcessedEvents.Add(new ProcessedEvent { EventId = evt.EventId, EventType = evt.EventType });
                break;
            }
            case "bid.outbid":
            {
                var evt = JsonSerializer.Deserialize<BidOutbidEvent>(json)!;
                if (await Seen(db, evt.EventId, cancellationToken)) return;
                Add(db, evt.PreviousUserId, evt.AuctionId, evt.EventType, "Bạn đã bị vượt giá", $"Mức giá dẫn đầu mới là {evt.NewAmount:N0} đồng.");
                db.ProcessedEvents.Add(new ProcessedEvent { EventId = evt.EventId, EventType = evt.EventType });
                break;
            }
            case "payment.deposit.paid":
            {
                var evt = JsonSerializer.Deserialize<DepositPaidEvent>(json)!;
                if (await Seen(db, evt.EventId, cancellationToken)) return;
                Add(db, evt.UserId, evt.AuctionId, evt.EventType, "Đã xác nhận tiền đặt trước", "Bạn đã đủ điều kiện tham gia trả giá.");
                db.ProcessedEvents.Add(new ProcessedEvent { EventId = evt.EventId, EventType = evt.EventType });
                break;
            }
            case "auction.winner.selected":
            {
                var evt = JsonSerializer.Deserialize<WinnerSelectedEvent>(json)!;
                if (await Seen(db, evt.EventId, cancellationToken)) return;
                if (evt.WinnerUserId.HasValue && evt.WinningAmount.HasValue)
                {
                    Add(db, evt.WinnerUserId.Value, evt.AuctionId, evt.EventType, "Chúc mừng bạn đã trúng đấu giá", $"Bạn đã trúng biển số {evt.PlateNumber} với giá {evt.WinningAmount:N0} đồng.");
                    var contactClient = scope.ServiceProvider.GetRequiredService<AuthContactClient>();
                    var contact = await contactClient.GetAsync(evt.WinnerUserId.Value, cancellationToken)
                        ?? throw new InvalidOperationException($"Cannot load contact for winner {evt.WinnerUserId.Value}");
                    if (!string.IsNullOrWhiteSpace(contact.Email))
                    {
                        var template = EmailTemplates.Winner(contact.FullName, contact.Email, evt.PlateNumber, evt.WinningAmount.Value, evt.DepositAmount, evt.ClosedAt, evt.ExtensionCount);
                        QueueEmail(db, evt.EventId, evt.WinnerUserId.Value, evt.AuctionId, contact.Email, contact.FullName, "AuctionWinner", template);
                    }
                }
                db.ProcessedEvents.Add(new ProcessedEvent { EventId = evt.EventId, EventType = evt.EventType });
                break;
            }
            case "payment.completed":
            {
                var evt = JsonSerializer.Deserialize<PaymentCompletedEvent>(json)!;
                if (await Seen(db, evt.EventId, cancellationToken)) return;
                Add(db, evt.UserId, evt.AuctionId, evt.EventType, "Thanh toán hoàn tất", $"Đã ghi nhận thanh toán {evt.Amount:N0} đồng.");
                db.ProcessedEvents.Add(new ProcessedEvent { EventId = evt.EventId, EventType = evt.EventType });
                break;
            }
            case "payment.refund.completed":
            {
                var evt = JsonSerializer.Deserialize<RefundCompletedEvent>(json)!;
                if (await Seen(db, evt.EventId, cancellationToken)) return;
                Add(db, evt.UserId, evt.AuctionId, evt.EventType, "Hoàn tiền đặt trước", $"Khoản {evt.Amount:N0} đồng đã được hoàn trả (mô phỏng).");
                db.ProcessedEvents.Add(new ProcessedEvent { EventId = evt.EventId, EventType = evt.EventType });
                break;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static void QueueEmail(NotificationDbContext db, Guid eventId, Guid? userId, Guid? auctionId, string email, string fullName, string templateName, (string Subject, string Html, string Text) content)
    {
        db.EmailMessages.Add(new EmailMessage
        {
            EventId = eventId,
            UserId = userId,
            AuctionId = auctionId,
            RecipientEmail = email,
            RecipientName = fullName,
            TemplateName = templateName,
            Subject = content.Subject,
            HtmlBody = content.Html,
            TextBody = content.Text
        });
    }

    private static void Add(NotificationDbContext db, Guid userId, Guid? auctionId, string type, string title, string message) =>
        db.Notifications.Add(new Notification { UserId = userId, AuctionId = auctionId, Type = type, Title = title, Message = message });

    private static Task<bool> Seen(NotificationDbContext db, Guid eventId, CancellationToken ct) => db.ProcessedEvents.AnyAsync(x => x.EventId == eventId, ct);
}
