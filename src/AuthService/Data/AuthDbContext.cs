using AuthService.Domain;
using BuildingBlocks.Outbox;
using Microsoft.EntityFrameworkCore;

namespace AuthService.Data;

public sealed class AuthDbContext : DbContext
{
    public AuthDbContext(DbContextOptions<AuthDbContext> options) : base(options) { }

    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<PhoneOtpChallenge> PhoneOtpChallenges => Set<PhoneOtpChallenge>();
    public DbSet<PendingRegistration> PendingRegistrations => Set<PendingRegistration>();
    public DbSet<PasswordResetChallenge> PasswordResetChallenges => Set<PasswordResetChallenge>();
    public DbSet<AdminAuditLog> AdminAuditLogs => Set<AdminAuditLog>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AppUser>(e =>
        {
            e.HasKey(x => x.UserId);
            e.HasIndex(x => x.Email).IsUnique().HasFilter("[Email] IS NOT NULL");
            e.HasIndex(x => x.PhoneNumber).IsUnique().HasFilter("[PhoneNumber] IS NOT NULL");
            e.HasIndex(x => x.GoogleSubject).IsUnique().HasFilter("[GoogleSubject] IS NOT NULL");
            e.HasIndex(x => x.FirebaseUid).IsUnique().HasFilter("[FirebaseUid] IS NOT NULL");
            e.Property(x => x.FullName).HasMaxLength(150).IsRequired();
            e.Property(x => x.Email).HasMaxLength(256);
            e.Property(x => x.PhoneNumber).HasMaxLength(30);
            e.Property(x => x.PasswordHash).HasMaxLength(512);
            e.Property(x => x.GoogleSubject).HasMaxLength(160);
            e.Property(x => x.FirebaseUid).HasMaxLength(160);
            e.Property(x => x.Role).HasMaxLength(50).IsRequired();
            e.Property(x => x.CreatedMethod).HasMaxLength(30).IsRequired();
        });

        modelBuilder.Entity<PhoneOtpChallenge>(e =>
        {
            e.HasKey(x => x.PhoneOtpChallengeId);
            e.HasIndex(x => new { x.PhoneNumber, x.CreatedAt });
            e.Property(x => x.PhoneNumber).HasMaxLength(30).IsRequired();
            e.Property(x => x.CodeHash).HasMaxLength(256).IsRequired();
        });

        modelBuilder.Entity<PendingRegistration>(e =>
        {
            e.HasKey(x => x.PendingRegistrationId);
            e.HasIndex(x => x.Email);
            e.HasIndex(x => x.PhoneNumber);
            e.Property(x => x.FullName).HasMaxLength(150).IsRequired();
            e.Property(x => x.Email).HasMaxLength(256).IsRequired();
            e.Property(x => x.PhoneNumber).HasMaxLength(30).IsRequired();
            e.Property(x => x.PasswordHash).HasMaxLength(512).IsRequired();
            e.Property(x => x.EmailCodeHash).HasMaxLength(256).IsRequired();
            e.Property(x => x.PhoneCodeHash).HasMaxLength(256);
            e.Property(x => x.PhoneProvider).HasMaxLength(30).IsRequired();
        });

        modelBuilder.Entity<PasswordResetChallenge>(e =>
        {
            e.HasKey(x => x.PasswordResetChallengeId);
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.Property(x => x.Email).HasMaxLength(256).IsRequired();
            e.Property(x => x.CodeHash).HasMaxLength(256).IsRequired();
        });

        modelBuilder.Entity<AdminAuditLog>(e =>
        {
            e.HasKey(x => x.AdminAuditLogId);
            e.HasIndex(x => x.CreatedAt);
            e.HasIndex(x => x.ActorUserId);
            e.Property(x => x.ActorName).HasMaxLength(150).IsRequired();
            e.Property(x => x.Action).HasMaxLength(100).IsRequired();
            e.Property(x => x.TargetType).HasMaxLength(80).IsRequired();
            e.Property(x => x.TargetId).HasMaxLength(100);
            e.Property(x => x.TargetName).HasMaxLength(200);
            e.Property(x => x.Reason).HasMaxLength(500);
            e.Property(x => x.IpAddress).HasMaxLength(80);
            e.Property(x => x.CorrelationId).HasMaxLength(100);
        });

        modelBuilder.Entity<OutboxMessage>(e =>
        {
            e.HasKey(x => x.OutboxId);
            e.Property(x => x.EventType).HasMaxLength(100).IsRequired();
            e.Property(x => x.Status).HasMaxLength(30).IsRequired();
        });
    }
}
