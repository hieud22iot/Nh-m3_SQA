using System.Net;
using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NotificationService.Data;

namespace NotificationService.Workers;

public sealed class EmailSenderWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly EmailOptions _options;
    private readonly ILogger<EmailSenderWorker> _logger;

    public EmailSenderWorker(IServiceScopeFactory scopeFactory, IOptions<EmailOptions> options, ILogger<EmailSenderWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<NotificationDbContext>();
            var pending = await db.EmailMessages.Where(x => x.Status == "Pending" && x.RetryCount < 3).OrderBy(x => x.CreatedAt).Take(10).ToListAsync(stoppingToken);

            foreach (var email in pending)
            {
                try
                {
                    if (!_options.Enabled || string.Equals(_options.Mode, "Log", StringComparison.OrdinalIgnoreCase))
                    {
                        _logger.LogInformation("EMAIL PREVIEW | To={To} | Subject={Subject} | Body={Body}", email.RecipientEmail, email.Subject, email.TextBody);
                        email.Status = _options.Enabled ? "Logged" : "Skipped";
                    }
                    else
                    {
                        var sanitizedPassword = (_options.Password ?? string.Empty).Replace(" ", "").Trim();
                        using var client = new SmtpClient(_options.Host, _options.Port)
                        {
                            EnableSsl = _options.EnableSsl,
                            UseDefaultCredentials = false,
                            Credentials = new NetworkCredential((_options.Username ?? string.Empty).Trim(), sanitizedPassword)
                        };
                        using var message = new MailMessage
                        {
                            From = new MailAddress(_options.FromAddress, _options.FromName),
                            Subject = email.Subject,
                            Body = email.HtmlBody,
                            IsBodyHtml = true
                        };
                        message.To.Add(new MailAddress(email.RecipientEmail, email.RecipientName));
                        await client.SendMailAsync(message);
                        email.Status = "Sent";
                    }
                    email.SentAt = DateTimeOffset.UtcNow;
                    email.LastError = null;
                }
                catch (Exception ex)
                {
                    email.RetryCount++;
                    email.LastError = ex.Message;
                    if (email.RetryCount >= 3) email.Status = "Failed";
                    _logger.LogError(ex, "Cannot send email {EmailMessageId}", email.EmailMessageId);
                }
            }

            await db.SaveChangesAsync(stoppingToken);
            await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
        }
    }
}
