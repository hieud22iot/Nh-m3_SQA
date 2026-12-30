using BiddingService.Domain;
using BuildingBlocks.Outbox;
using Microsoft.EntityFrameworkCore;

namespace BiddingService.Data;

public sealed class BiddingDbContext : DbContext
{
    public BiddingDbContext(DbContextOptions<BiddingDbContext> options) : base(options) { }
    public DbSet<AuctionBidState> AuctionBidStates => Set<AuctionBidState>();
    public DbSet<Bid> Bids => Set<Bid>();
    public DbSet<AuctionEligibility> AuctionEligibility => Set<AuctionEligibility>();
    public DbSet<ProcessedEvent> ProcessedEvents => Set<ProcessedEvent>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AuctionBidState>(e =>
        {
            e.HasKey(x => x.AuctionId);
            e.Property(x => x.CurrentHighestBid).HasPrecision(18, 2);
            e.Property(x => x.StartingPrice).HasPrecision(18, 2);
            e.Property(x => x.StepPrice).HasPrecision(18, 2);
            e.Property(x => x.Status).HasMaxLength(30).IsRequired();
            e.Property(x => x.RowVersion).IsRowVersion();
        });

        modelBuilder.Entity<Bid>(e =>
        {
            e.HasKey(x => x.BidId);
            e.HasIndex(x => new { x.AuctionId, x.UserId, x.IdempotencyKey }).IsUnique();
            e.HasIndex(x => new { x.AuctionId, x.BidTime });
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.IdempotencyKey).HasMaxLength(150).IsRequired();
            e.Property(x => x.Status).HasMaxLength(30).IsRequired();
            e.Property(x => x.RejectReason).HasMaxLength(255);
        });

        modelBuilder.Entity<AuctionEligibility>(e =>
        {
            e.HasKey(x => new { x.AuctionId, x.UserId });
            e.Property(x => x.DepositStatus).HasMaxLength(30).IsRequired();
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
