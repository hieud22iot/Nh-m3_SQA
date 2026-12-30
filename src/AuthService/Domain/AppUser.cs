namespace AuthService.Domain;

public sealed class AppUser
{
    public Guid UserId { get; set; } = Guid.NewGuid();
    public string FullName { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? PhoneNumber { get; set; }
    public string? PasswordHash { get; set; }
    public string? GoogleSubject { get; set; }
    public string? FirebaseUid { get; set; }
    public string Role { get; set; } = "Bidder";
    public string CreatedMethod { get; set; } = "Local";
    public bool EmailVerified { get; set; }
    public bool PhoneVerified { get; set; }
    public bool IsActive { get; set; } = true;
    public int TokenVersion { get; set; }
    public int FailedLoginCount { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastLoginAt { get; set; }
    public DateTimeOffset? PasswordChangedAt { get; set; }
}

public sealed class PhoneOtpChallenge
{
    public Guid PhoneOtpChallengeId { get; set; } = Guid.NewGuid();
    public string PhoneNumber { get; set; } = string.Empty;
    public string CodeHash { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; set; }
    public int Attempts { get; set; }
    public bool IsUsed { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class PendingRegistration
{
    public Guid PendingRegistrationId { get; set; } = Guid.NewGuid();
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string EmailCodeHash { get; set; } = string.Empty;
    public string? PhoneCodeHash { get; set; }
    public string PhoneProvider { get; set; } = "Server";
    public bool EmailVerified { get; set; }
    public bool PhoneVerified { get; set; }
    public int EmailAttempts { get; set; }
    public int PhoneAttempts { get; set; }
    public int EmailResendCount { get; set; }
    public int PhoneResendCount { get; set; }
    public DateTimeOffset LastEmailSentAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastPhoneSentAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAt { get; set; }
}

public sealed class PasswordResetChallenge
{
    public Guid PasswordResetChallengeId { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string Email { get; set; } = string.Empty;
    public string CodeHash { get; set; } = string.Empty;
    public int Attempts { get; set; }
    public bool IsUsed { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class AdminAuditLog
{
    public Guid AdminAuditLogId { get; set; } = Guid.NewGuid();
    public Guid? ActorUserId { get; set; }
    public string ActorName { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string TargetType { get; set; } = string.Empty;
    public string? TargetId { get; set; }
    public string? TargetName { get; set; }
    public string? Reason { get; set; }
    public string? DetailsJson { get; set; }
    public string? IpAddress { get; set; }
    public string? CorrelationId { get; set; }
    public bool Success { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
