using AuctionService.Domain;
using BuildingBlocks.Outbox;
using Microsoft.EntityFrameworkCore;

namespace AuctionService.Data;

public sealed class AuctionDbContext : DbContext
{
    public AuctionDbContext(DbContextOptions<AuctionDbContext> options) : base(options) { }
    public DbSet<Auction> Auctions => Set<Auction>();
    public DbSet<AuctionParticipant> Participants => Set<AuctionParticipant>();
    public DbSet<ProcessedEvent> ProcessedEvents => Set<ProcessedEvent>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Auction>(e =>
        {
            e.HasKey(x => x.AuctionId);
            e.Property(x => x.PlateNumber).HasMaxLength(30).IsRequired();
            e.Property(x => x.ProvinceCode).HasMaxLength(10).IsRequired();
            e.Property(x => x.VehicleType).HasMaxLength(40).IsRequired();
            e.Property(x => x.Description).HasMaxLength(1000);
            e.Property(x => x.Status).HasMaxLength(30).IsRequired();
            e.Property(x => x.StartingPrice).HasPrecision(18, 2);
            e.Property(x => x.StepPrice).HasPrecision(18, 2);
            e.Property(x => x.DepositAmount).HasPrecision(18, 2);
            e.Property(x => x.WinningAmount).HasPrecision(18, 2);
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasMany(x => x.Participants).WithOne().HasForeignKey(x => x.AuctionId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AuctionParticipant>(e =>
        {
            e.HasKey(x => x.AuctionParticipantId);
            e.HasIndex(x => new { x.AuctionId, x.UserId }).IsUnique();
            e.Property(x => x.Status).HasMaxLength(30).IsRequired();
            e.Property(x => x.DepositAmount).HasPrecision(18, 2);
        });

        modelBuilder.Entity<ProcessedEvent>(e =>
        {
            e.HasKey(x => x.EventId);
            e.Property(x => x.EventType).HasMaxLength(100).IsRequired();
        });

        modelBuilder.Entity<OutboxMessage>(e =>
        {
            e.HasKey(x => x.OutboxId);
            e.Property(x => x.EventType).HasMaxLength(100).IsRequired();
            e.Property(x => x.Status).HasMaxLength(30).IsRequired();
        });
    }
}

public sealed class ProcessedEvent
{
    public Guid EventId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public DateTimeOffset ProcessedAt { get; set; } = DateTimeOffset.UtcNow;
}
