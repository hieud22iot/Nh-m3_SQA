using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using BiddingService;
using BiddingService.Data;
using BiddingService.Hubs;
using BiddingService.Services;
using BiddingService.Workers;
using BuildingBlocks.Correlation;
using BuildingBlocks.Messaging;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<BiddingDbContext>(opt => opt.UseSqlServer(builder.Configuration.GetConnectionString("Default")));
builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection("RabbitMq"));
builder.Services.Configure<RedisOptions>(builder.Configuration.GetSection("Redis"));
builder.Services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(builder.Configuration.GetSection("Redis").Get<RedisOptions>()?.ConnectionString ?? "redis:6379"));
builder.Services.AddSingleton<IEventBus, RabbitMqEventBus>();
builder.Services.AddScoped<BidService>();
builder.Services.AddSingleton<RedisAuctionLock>();
builder.Services.AddSignalR();
builder.Services.AddHostedService<BiddingOutboxPublisher>();
builder.Services.AddHostedService<AuctionEventsConsumer>();
builder.Services.AddHostedService<AuctionCloseScheduler>();
builder.Services.AddHealthChecks().AddDbContextCheck<BiddingDbContext>().AddRedis(builder.Configuration.GetSection("Redis").Get<RedisOptions>()?.ConnectionString ?? "redis:6379");

var jwt = builder.Configuration.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(opt =>
{
    opt.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ClockSkew = TimeSpan.FromSeconds(15),
        ValidIssuer = jwt.Issuer,
        ValidAudience = jwt.Audience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Secret))
    };
    opt.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var token = context.Request.Query["access_token"];
            if (!string.IsNullOrWhiteSpace(token) && context.HttpContext.Request.Path.StartsWithSegments("/biddingHub")) context.Token = token;
            return Task.CompletedTask;
        }
    };
});
builder.Services.AddAuthorization(options => options.AddPolicy("AdminOnly", policy => policy.RequireRole("Admin")));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("bid-policy", http =>
    {
        var key = http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? http.Connection.RemoteIpAddress?.ToString() ?? "anonymous";
        return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 3,
            Window = TimeSpan.FromSeconds(1),
            QueueLimit = 0,
            AutoReplenishment = true
        });
    });
});

var app = builder.Build();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<BiddingDbContext>();
    await db.Database.EnsureCreatedAsync();
}

app.MapHub<AuctionHub>("/biddingHub");

app.MapPost("/bids", async (BidRequest req, HttpContext http, BidService bidService, CancellationToken ct) =>
{
    var key = http.Request.Headers["X-Idempotency-Key"].ToString();
    var correlationId = http.Items[CorrelationId.HeaderName]?.ToString() ?? CorrelationId.New();
    return await bidService.PlaceBidAsync(req, http.User, key, correlationId, ct);
}).RequireAuthorization().RequireRateLimiting("bid-policy");

app.MapGet("/bids/auctions/{auctionId:guid}/state", async (Guid auctionId, BiddingDbContext db) =>
{
    var state = await db.AuctionBidStates.AsNoTracking().SingleOrDefaultAsync(x => x.AuctionId == auctionId);
    if (state is null) return Results.NotFound();
    return Results.Ok(new
    {
        state.AuctionId, state.Status, state.StartTime, state.OriginalEndTime, state.CurrentEndTime, endTime = state.CurrentEndTime,
        state.StartingPrice, state.StepPrice, state.CurrentHighestBid, state.LastBidTime, state.ExtensionCount,
        state.ExtensionThresholdSeconds, state.ExtensionDurationSeconds, state.ClosedAt,
        currentBidderCode = state.CurrentWinnerUserId.HasValue ? MaskUser(state.CurrentWinnerUserId.Value) : null,
        serverTime = DateTimeOffset.UtcNow
    });
});

app.MapGet("/bids/auctions/{auctionId:guid}/history", async (Guid auctionId, int? take, BiddingDbContext db) =>
{
    var limit = Math.Clamp(take ?? 30, 1, 100);
    var bids = await db.Bids.AsNoTracking().Where(x => x.AuctionId == auctionId && x.Status == "Accepted").OrderByDescending(x => x.BidTime).Take(limit).ToListAsync();
    return Results.Ok(bids.Select(x => new { x.BidId, x.AuctionId, bidderCode = MaskUser(x.UserId), x.Amount, x.BidTime }));
});

app.MapGet("/bids/auctions/{auctionId:guid}/my-bids", async (Guid auctionId, ClaimsPrincipal principal, BiddingDbContext db) =>
{
    if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Results.Unauthorized();
    var bids = await db.Bids.AsNoTracking().Where(x => x.AuctionId == auctionId && x.UserId == userId).OrderByDescending(x => x.BidTime).Take(100).ToListAsync();
    return Results.Ok(bids.Select(x => new { x.BidId, x.AuctionId, x.Amount, x.BidTime, x.Status, x.RejectReason }));
}).RequireAuthorization();

app.MapGet("/bids/auctions/{auctionId:guid}/eligibility", async (Guid auctionId, ClaimsPrincipal principal, BiddingDbContext db) =>
{
    if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Results.Unauthorized();
    var eligibility = await db.AuctionEligibility.AsNoTracking().SingleOrDefaultAsync(x => x.AuctionId == auctionId && x.UserId == userId);
    return Results.Ok(new { auctionId, eligible = eligibility?.DepositStatus == "Paid", depositStatus = eligibility?.DepositStatus ?? "Pending", eligibility?.EligibleAt });
}).RequireAuthorization();

app.MapGet("/bids/auctions/{auctionId:guid}/admin", async (Guid auctionId, BiddingDbContext db) =>
{
    var bids = await db.Bids.AsNoTracking().Where(x => x.AuctionId == auctionId).OrderByDescending(x => x.BidTime).Take(200).ToListAsync();
    return Results.Ok(bids);
}).RequireAuthorization("AdminOnly");

app.MapHealthChecks("/health");
app.Run();

static string MaskUser(Guid id) => $"NĐG-{id.ToString("N")[..6].ToUpperInvariant()}";
