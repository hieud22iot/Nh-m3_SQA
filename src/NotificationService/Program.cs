using System.Security.Claims;
using System.Text;
using BuildingBlocks.Correlation;
using BuildingBlocks.Messaging;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using NotificationService;
using NotificationService.Data;
using NotificationService.Services;
using NotificationService.Workers;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<NotificationDbContext>(opt => opt.UseSqlServer(builder.Configuration.GetConnectionString("Default")));
builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection("RabbitMq"));
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection("Email"));
builder.Services.Configure<AuthServiceOptions>(builder.Configuration.GetSection("AuthService"));
builder.Services.AddHttpClient<AuthContactClient>();
builder.Services.AddHostedService<NotificationConsumer>();
builder.Services.AddHostedService<EmailSenderWorker>();
builder.Services.AddHealthChecks().AddDbContextCheck<NotificationDbContext>();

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
builder.Services.AddAuthorization();

var app = builder.Build();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<NotificationDbContext>();
    await db.Database.EnsureCreatedAsync();
}

app.MapGet("/notifications/me", async (ClaimsPrincipal principal, NotificationDbContext db) =>
{
    if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Results.Unauthorized();
    var items = await db.Notifications.AsNoTracking().Where(x => x.UserId == userId).OrderByDescending(x => x.CreatedAt).Take(100).ToListAsync();
    return Results.Ok(items);
}).RequireAuthorization();

app.MapPost("/notifications/{notificationId:guid}/read", async (Guid notificationId, ClaimsPrincipal principal, NotificationDbContext db) =>
{
    if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Results.Unauthorized();
    var item = await db.Notifications.SingleOrDefaultAsync(x => x.NotificationId == notificationId && x.UserId == userId);
    if (item is null) return Results.NotFound();
    item.IsRead = true;
    item.ReadAt = DateTimeOffset.UtcNow;
    await db.SaveChangesAsync();
    return Results.Ok(item);
}).RequireAuthorization();

app.MapGet("/notifications/admin/emails", async (NotificationDbContext db) =>
{
    var emails = await db.EmailMessages.AsNoTracking().OrderByDescending(x => x.CreatedAt).Take(200).ToListAsync();
    return Results.Ok(emails);
}).RequireAuthorization(policy => policy.RequireRole("Admin"));

app.MapHealthChecks("/health");
app.Run();
