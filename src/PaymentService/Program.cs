using System.Security.Claims;
using System.Text;
using System.Text.Json;
using BuildingBlocks.Correlation;
using BuildingBlocks.Events;
using BuildingBlocks.Messaging;
using BuildingBlocks.Outbox;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using PaymentService;
using PaymentService.Data;
using PaymentService.Workers;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<PaymentDbContext>(opt => opt.UseSqlServer(builder.Configuration.GetConnectionString("Default")));
builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection("RabbitMq"));
builder.Services.AddSingleton<IEventBus, RabbitMqEventBus>();
builder.Services.AddHostedService<PaymentOutboxPublisher>();
builder.Services.AddHostedService<PaymentConsumers>();
builder.Services.AddHealthChecks().AddDbContextCheck<PaymentDbContext>();

var jwt = builder.Configuration.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(opt =>
{
    opt.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true, ValidateAudience = true, ValidateLifetime = true, ValidateIssuerSigningKey = true,
        ClockSkew = TimeSpan.FromSeconds(15), ValidIssuer = jwt.Issuer, ValidAudience = jwt.Audience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Secret))
    };
});
builder.Services.AddAuthorization(options => options.AddPolicy("AdminOnly", policy => policy.RequireRole("Admin")));

var app = builder.Build();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
    await db.Database.EnsureCreatedAsync();
}

app.MapPost("/payments/deposits/{auctionId:guid}/confirm", async (Guid auctionId, ClaimsPrincipal principal, HttpContext http, PaymentDbContext db) =>
{
    if (!TryUserId(principal, out var userId)) return Results.Unauthorized();
    var deposit = await db.Deposits.SingleOrDefaultAsync(x => x.AuctionId == auctionId && x.UserId == userId);
    if (deposit is null) return Results.NotFound(new { code = "DepositNotFound", message = "Bạn chưa đăng ký phiên đấu giá này." });
    if (deposit.Status == "Paid") return Results.Ok(deposit);

    deposit.Status = "Paid";
    deposit.PaidAt = DateTimeOffset.UtcNow;
    var evt = new DepositPaidEvent(Guid.NewGuid(), "DepositPaid", DateTimeOffset.UtcNow, Correlation(http), deposit.PaymentId, deposit.AuctionId, deposit.UserId, deposit.Amount);
    db.OutboxMessages.Add(new OutboxMessage { EventType = evt.EventType, AggregateId = deposit.AuctionId, PayloadJson = JsonSerializer.Serialize(evt) });
    await db.SaveChangesAsync();
    return Results.Ok(deposit);
}).RequireAuthorization();

app.MapGet("/payments/me", async (ClaimsPrincipal principal, PaymentDbContext db) =>
{
    if (!TryUserId(principal, out var userId)) return Results.Unauthorized();
    var deposits = await db.Deposits.AsNoTracking().Where(x => x.UserId == userId).OrderByDescending(x => x.CreatedAt).ToListAsync();
    var settlements = await db.Settlements.AsNoTracking().Where(x => x.WinnerUserId == userId).OrderByDescending(x => x.CreatedAt).ToListAsync();
    var refunds = await db.Refunds.AsNoTracking().Where(x => x.UserId == userId).OrderByDescending(x => x.CreatedAt).ToListAsync();
    return Results.Ok(new { deposits, settlements, refunds });
}).RequireAuthorization();

app.MapPost("/payments/settlements/{settlementId:guid}/confirm", async (Guid settlementId, ClaimsPrincipal principal, HttpContext http, PaymentDbContext db) =>
{
    if (!TryUserId(principal, out var userId)) return Results.Unauthorized();
    var settlement = await db.Settlements.SingleOrDefaultAsync(x => x.SettlementId == settlementId);
    if (settlement is null) return Results.NotFound();
    var isAdmin = principal.IsInRole("Admin");
    if (!isAdmin && settlement.WinnerUserId != userId) return Results.Forbid();
    if (settlement.Status == "Paid") return Results.Ok(settlement);

    settlement.Status = "Paid";
    settlement.PaidAt = DateTimeOffset.UtcNow;
    var evt = new PaymentCompletedEvent(Guid.NewGuid(), "PaymentCompleted", DateTimeOffset.UtcNow, Correlation(http), settlement.AuctionId, settlement.WinnerUserId, settlement.AmountDue, "WinnerSettlement");
    db.OutboxMessages.Add(new OutboxMessage { EventType = evt.EventType, AggregateId = settlement.AuctionId, PayloadJson = JsonSerializer.Serialize(evt) });
    await db.SaveChangesAsync();
    return Results.Ok(settlement);
}).RequireAuthorization();

app.MapPost("/payments/refunds/{refundId:guid}/confirm", async (Guid refundId, HttpContext http, PaymentDbContext db) =>
{
    var refund = await db.Refunds.SingleOrDefaultAsync(x => x.RefundId == refundId);
    if (refund is null) return Results.NotFound();
    if (refund.Status == "Refunded") return Results.Ok(refund);
    refund.Status = "Refunded";
    refund.RefundedAt = DateTimeOffset.UtcNow;
    var evt = new RefundCompletedEvent(Guid.NewGuid(), "RefundCompleted", DateTimeOffset.UtcNow, Correlation(http), refund.AuctionId, refund.UserId, refund.Amount);
    db.OutboxMessages.Add(new OutboxMessage { EventType = evt.EventType, AggregateId = refund.AuctionId, PayloadJson = JsonSerializer.Serialize(evt) });
    await db.SaveChangesAsync();
    return Results.Ok(refund);
}).RequireAuthorization("AdminOnly");

app.MapGet("/payments/admin", async (PaymentDbContext db) => Results.Ok(new
{
    deposits = await db.Deposits.AsNoTracking().OrderByDescending(x => x.CreatedAt).ToListAsync(),
    settlements = await db.Settlements.AsNoTracking().OrderByDescending(x => x.CreatedAt).ToListAsync(),
    refunds = await db.Refunds.AsNoTracking().OrderByDescending(x => x.CreatedAt).ToListAsync()
})).RequireAuthorization("AdminOnly");

app.MapHealthChecks("/health");
app.Run();

static bool TryUserId(ClaimsPrincipal principal, out Guid id) => Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out id);
static string Correlation(HttpContext http) => http.Items[CorrelationId.HeaderName]?.ToString() ?? CorrelationId.New();
