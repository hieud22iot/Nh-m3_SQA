using System.Text;
using BuildingBlocks.Correlation;
using BuildingBlocks.Messaging;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using ReportService;
using ReportService.Data;
using ReportService.Workers;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<ReportDbContext>(opt => opt.UseSqlServer(builder.Configuration.GetConnectionString("Default")));
builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection("RabbitMq"));
builder.Services.AddHostedService<ReportProjectionConsumer>();
builder.Services.AddHealthChecks().AddDbContextCheck<ReportDbContext>();

var jwt = builder.Configuration.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(opt => opt.TokenValidationParameters = new TokenValidationParameters
{
    ValidateIssuer = true, ValidateAudience = true, ValidateLifetime = true, ValidateIssuerSigningKey = true,
    ValidIssuer = jwt.Issuer, ValidAudience = jwt.Audience, ClockSkew = TimeSpan.FromSeconds(15),
    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Secret))
});
builder.Services.AddAuthorization();

var app = builder.Build();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ReportDbContext>();
    await db.Database.EnsureCreatedAsync();
}

app.MapGet("/reports/dashboard", async (ReportDbContext db) =>
{
    var totalAuctions = await db.AuctionStats.CountAsync();
    var openAuctions = await db.AuctionStats.CountAsync(x => x.Status == "Open");
    var closedAuctions = await db.AuctionStats.CountAsync(x => x.Status == "Closed" || x.Status == "Completed");
    var totalBids = await db.AuctionStats.SumAsync(x => (int?)x.BidCount) ?? 0;
    var totalWinningValue = await db.AuctionStats.SumAsync(x => x.WinningAmount) ?? 0m;
    var actualRevenue = await db.AuctionStats.SumAsync(x => (decimal?)x.RevenueAmount) ?? 0m;
    var auctions = await db.AuctionStats.AsNoTracking().OrderByDescending(x => x.LastUpdatedAt).Take(30).ToListAsync();
    return Results.Ok(new { totalAuctions, openAuctions, closedAuctions, totalBids, totalWinningValue, actualRevenue, auctions });
});

app.MapGet("/reports/dashboard/analytics", async (int? days, ReportDbContext db) =>
{
    var takeDays = Math.Clamp(days ?? 14, 7, 90);
    var start = DateTime.UtcNow.Date.AddDays(-(takeDays - 1));
    var stored = await db.DailyMetrics.AsNoTracking().Where(x => x.Date >= start).OrderBy(x => x.Date).ToListAsync();
    var byDate = stored.ToDictionary(x => x.Date.Date);
    var trend = Enumerable.Range(0, takeDays).Select(offset =>
    {
        var date = start.AddDays(offset);
        byDate.TryGetValue(date, out var metric);
        return new
        {
            date = date.ToString("yyyy-MM-dd"),
            auctions = metric?.AuctionsCreated ?? 0,
            bids = metric?.BidsPlaced ?? 0,
            users = metric?.UsersRegistered ?? 0,
            payments = metric?.PaymentsCompleted ?? 0,
            revenue = metric?.RevenueAmount ?? 0m
        };
    });

    var statusBreakdown = await db.AuctionStats.AsNoTracking()
        .GroupBy(x => x.Status)
        .Select(group => new { status = group.Key, value = group.Count() })
        .ToListAsync();
    var topAuctions = await db.AuctionStats.AsNoTracking()
        .OrderByDescending(x => x.BidCount)
        .ThenByDescending(x => x.HighestAmount)
        .Take(8)
        .Select(x => new { x.AuctionId, x.PlateNumber, x.Status, x.BidCount, x.HighestAmount, x.WinningAmount, x.ExtensionCount })
        .ToListAsync();

    return Results.Ok(new { trend, statusBreakdown, topAuctions, generatedAt = DateTimeOffset.UtcNow });
});

app.MapGet("/reports/auctions/{auctionId:guid}", async (Guid auctionId, ReportDbContext db) =>
{
    var stat = await db.AuctionStats.AsNoTracking().SingleOrDefaultAsync(x => x.AuctionId == auctionId);
    return stat is null ? Results.NotFound() : Results.Ok(stat);
});

app.MapHealthChecks("/health");
app.Run();
