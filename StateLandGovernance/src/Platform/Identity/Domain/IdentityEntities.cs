namespace StateLandGovernance.Identity.Domain;

public static class IdentityRoles
{
    public const string Applicant = "Applicant";
    public const string Officer = "Officer";
    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Applicant, Officer };
}

public static class UserStatus
{
    public const string Active = "active";
    public const string Disabled = "disabled";
}

/// <summary>An account. <see cref="Id"/> equals the actor id already used by cases, grants and C4 records.</summary>
public sealed class UserAccount
{
    public Guid Id { get; set; }
    public string Username { get; set; } = "";
    public string NormalizedUsername { get; set; } = "";
    public string Email { get; set; } = "";
    public string NormalizedEmail { get; set; } = "";
    public DateTimeOffset? EmailConfirmedAt { get; set; }
    public string DisplayName { get; set; } = "";
    public string? DisplayRole { get; set; }
    public string Role { get; set; } = IdentityRoles.Applicant;
    public string? InstitutionCode { get; set; }
    /// <summary>Optional landing path imported from the legacy profile; computed from role/institution when null.</summary>
    public string? HomePath { get; set; }
    public string Status { get; set; } = UserStatus.Active;
    public string PasswordHash { get; set; } = "";
    public DateTimeOffset PasswordChangedAt { get; set; }
    public bool MustChangePassword { get; set; }
    public int FailedLoginCount { get; set; }
    /// <summary>How many consecutive lockouts have happened without a successful sign-in (drives doubling).</summary>
    public int LockoutLevel { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
    public DateTimeOffset? LastLoginAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>One refresh token. Only the SHA-256 of the opaque value is stored.</summary>
public sealed class RefreshToken
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid FamilyId { get; set; }
    public byte[] TokenHash { get; set; } = Array.Empty<byte>();
    public DateTimeOffset IssuedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset AbsoluteExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
    public Guid? ReplacedById { get; set; }
    public Guid? RotatedFromId { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? RevokedReason { get; set; }
    public string? Ip { get; set; }
    public string? UserAgent { get; set; }
}

/// <summary>Append-only audit row. No password, hash or token is ever written here.</summary>
public sealed class LoginEvent
{
    public long Id { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public Guid? UserId { get; set; }
    public string? UsernameAttempted { get; set; }
    public string EventType { get; set; } = "";
    public string? Ip { get; set; }
    public string? UserAgent { get; set; }
    public string? CorrelationId { get; set; }
    /// <summary>Small JSON object with non-secret context.</summary>
    public string? Detail { get; set; }
}

/// <summary>Extension point for an external identity provider (SL-UDI / OIDC). Unused in phase 1.</summary>
public sealed class ExternalIdentity
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Provider { get; set; } = "";
    public string Subject { get; set; } = "";
    public DateTimeOffset LinkedAt { get; set; }
}

public static class LoginEventTypes
{
    public const string SignInSuccess = "sign_in_success";
    public const string SignInFailure = "sign_in_failure";
    public const string Locked = "locked";
    public const string Unlocked = "unlocked";
    public const string Refresh = "refresh";
    public const string RefreshReuseDetected = "refresh_reuse_detected";
    public const string RefreshRejected = "refresh_rejected";
    public const string SignOut = "sign_out";
    public const string PasswordChanged = "password_changed";
    public const string PasswordChangeFailed = "password_change_failed";
    public const string PasswordReset = "password_reset";
    public const string PasswordUpgraded = "password_hash_upgraded";
    public const string UserCreated = "user_created";
    public const string UserImported = "user_imported";
    public const string UserDisabled = "user_disabled";
    public const string UserEnabled = "user_enabled";
    public const string SessionsRevoked = "sessions_revoked";
    public const string GrantsExtended = "grants_extended";
    public const string SignUp = "sign_up";
    public const string EmailVerified = "email_verified";
    public const string VerificationSent = "verification_sent";
    public const string PermissionGranted = "permission_granted";
    public const string PermissionRevoked = "permission_revoked";
    public const string UserUpdated = "user_updated";
}

public sealed class UserPermission
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Permission { get; set; } = "";
    public DateTimeOffset GrantedAt { get; set; }
    public string GrantedBy { get; set; } = "";
    public DateTimeOffset? ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? RevokedBy { get; set; }
}

public sealed class EmailVerificationToken
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public byte[] TokenHash { get; set; } = Array.Empty<byte>();
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
}
