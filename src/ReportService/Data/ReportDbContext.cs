using Microsoft.EntityFrameworkCore;
using ReportService.Domain;

namespace ReportService.Data;

public sealed class ReportDbContext : DbContext
{
    public ReportDbContext(DbContextOptions<ReportDbContext> options) : base(options) { }
    public DbSet<AuctionStats> AuctionStats => Set<AuctionStats>();
    public DbSet<ProcessedEvent> ProcessedEvents => Set<ProcessedEvent>();
    public DbSet<DailyMetric> DailyMetrics => Set<DailyMetric>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AuctionStats>(e =>
        {
            e.HasKey(x => x.AuctionId);
            e.Property(x => x.PlateNumber).HasMaxLength(30).IsRequired();
            e.Property(x => x.Status).HasMaxLength(30).IsRequired();
            e.Property(x => x.StartingPrice).HasPrecision(18, 2);
            e.Property(x => x.StepPrice).HasPrecision(18, 2);
            e.Property(x => x.HighestAmount).HasPrecision(18, 2);
            e.Property(x => x.WinningAmount).HasPrecision(18, 2);
            e.Property(x => x.RevenueAmount).HasPrecision(18, 2);
        });
        modelBuilder.Entity<ProcessedEvent>().HasKey(x => x.EventId);
        modelBuilder.Entity<DailyMetric>(e =>
        {
            e.HasKey(x => x.Date);
            e.Property(x => x.Date).HasColumnType("date");
            e.Property(x => x.RevenueAmount).HasPrecision(18, 2);
        });
    }
}
