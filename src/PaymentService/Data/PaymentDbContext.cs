using BuildingBlocks.Outbox;
using Microsoft.EntityFrameworkCore;
using PaymentService.Domain;

namespace PaymentService.Data;

public sealed class PaymentDbContext : DbContext
{
    public PaymentDbContext(DbContextOptions<PaymentDbContext> options) : base(options) { }
    public DbSet<Deposit> Deposits => Set<Deposit>();
    public DbSet<Settlement> Settlements => Set<Settlement>();
    public DbSet<Refund> Refunds => Set<Refund>();
    public DbSet<ProcessedEvent> ProcessedEvents => Set<ProcessedEvent>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Deposit>(e =>
        {
            e.HasKey(x => x.PaymentId);
            e.HasIndex(x => new { x.AuctionId, x.UserId }).IsUnique();
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.Status).HasMaxLength(30).IsRequired();
        });
        modelBuilder.Entity<Settlement>(e =>
        {
            e.HasKey(x => x.SettlementId);
            e.HasIndex(x => x.AuctionId).IsUnique();
            e.Property(x => x.WinningAmount).HasPrecision(18, 2);
            e.Property(x => x.DepositDeducted).HasPrecision(18, 2);
            e.Property(x => x.AmountDue).HasPrecision(18, 2);
            e.Property(x => x.Status).HasMaxLength(30).IsRequired();
        });
        modelBuilder.Entity<Refund>(e =>
        {
            e.HasKey(x => x.RefundId);
            e.HasIndex(x => new { x.AuctionId, x.UserId }).IsUnique();
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.Status).HasMaxLength(30).IsRequired();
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
