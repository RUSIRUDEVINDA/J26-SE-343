using Microsoft.EntityFrameworkCore;
using StateLandGovernance.Identity.Domain;
using StateLandGovernance.Identity.Persistence;
using StateLandGovernance.Identity.Security;

namespace StateLandGovernance.Identity.Services;

public sealed record UserSummary(
    Guid Id, string Username, string DisplayName, string Role, string? InstitutionCode, string Status,
    bool MustChangePassword, bool Locked, DateTimeOffset? LockedUntil, DateTimeOffset? LastLoginAt, bool NeedsHashUpgrade);

public sealed class IdentityAdminException(string message) : Exception(message);

/// <summary>Operator actions used by IdentityAdmin. Passwords arrive as arguments of these methods only
/// (the CLI reads them from an environment variable or a hidden prompt); only the salted hash is stored.</summary>
public sealed class IdentityAdministration(AuthDbContext db, IdentityService identity, TimeProvider clock)
{
    public async Task<UserAccount> CreateUserAsync(NewUser spec, string password, string createdBy, CancellationToken ct = default)
    {
        var username = (spec.Username ?? "").Trim();
        var normalized = IdentityService.Normalize(username);
        if (normalized.Length is < 3 or > 100 || normalized.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
            throw new IdentityAdminException("Username must be 3-100 characters with no spaces.");
        if (!IdentityRoles.All.Contains(spec.Role))
            throw new IdentityAdminException($"Role must be one of: {string.Join(", ", IdentityRoles.All.Order())}.");
        if (spec.Role == IdentityRoles.Officer && string.IsNullOrWhiteSpace(spec.InstitutionCode))
            throw new IdentityAdminException("Officers need an institution code.");
        if (PasswordPolicy.Validate(password, username) is { } problem) throw new IdentityAdminException(problem);
        if (await db.Users.AnyAsync(u => u.NormalizedUsername == normalized, ct)) throw new IdentityAdminException("That username already exists.");
        var id = spec.ActorId ?? Guid.NewGuid();
        if (id == Guid.Empty || await db.Users.AnyAsync(u => u.Id == id, ct)) throw new IdentityAdminException("That actor id is empty or already used.");

        var now = clock.GetUtcNow();
        var user = new UserAccount
        {
            Id = id, Username = username, NormalizedUsername = normalized,
            DisplayName = string.IsNullOrWhiteSpace(spec.DisplayName) ? username : spec.DisplayName.Trim(),
            DisplayRole = spec.DisplayRole, Role = spec.Role, InstitutionCode = spec.InstitutionCode?.Trim(), HomePath = spec.HomePath,
            Status = UserStatus.Active, PasswordHash = PasswordHasher.Hash(password), PasswordChangedAt = now,
            CreatedAt = now, UpdatedAt = now, CreatedBy = createdBy,
        };
        db.Users.Add(user);
        db.LoginEvents.Add(Event(user.Id, normalized, LoginEventTypes.UserCreated, now, createdBy));
        await db.SaveChangesAsync(ct);
        return user;
    }

    public async Task ResetPasswordAsync(string username, string password, bool mustChange, string actor, CancellationToken ct = default)
    {
        var user = await Require(username, ct);
        if (PasswordPolicy.Validate(password, user.Username) is { } problem) throw new IdentityAdminException(problem);
        var now = clock.GetUtcNow();
        user.PasswordHash = PasswordHasher.Hash(password);
        user.PasswordChangedAt = now; user.MustChangePassword = mustChange; user.UpdatedAt = now;
        user.FailedLoginCount = 0; user.LockoutLevel = 0; user.LockedUntil = null;
        db.LoginEvents.Add(Event(user.Id, user.NormalizedUsername, LoginEventTypes.PasswordReset, now, actor));
        await db.SaveChangesAsync(ct);
        await identity.RevokeAllSessionsAsync(user.Id, "password_reset", null, ct);
    }

    public async Task UnlockAsync(string username, string actor, CancellationToken ct = default)
    {
        var user = await Require(username, ct);
        var now = clock.GetUtcNow();
        user.FailedLoginCount = 0; user.LockoutLevel = 0; user.LockedUntil = null; user.UpdatedAt = now;
        db.LoginEvents.Add(Event(user.Id, user.NormalizedUsername, LoginEventTypes.Unlocked, now, actor));
        await db.SaveChangesAsync(ct);
    }

    public async Task SetActiveAsync(string username, bool active, string actor, CancellationToken ct = default)
    {
        var user = await Require(username, ct);
        var now = clock.GetUtcNow();
        user.Status = active ? UserStatus.Active : UserStatus.Disabled; user.UpdatedAt = now;
        db.LoginEvents.Add(Event(user.Id, user.NormalizedUsername, active ? LoginEventTypes.UserEnabled : LoginEventTypes.UserDisabled, now, actor));
        await db.SaveChangesAsync(ct);
        if (!active) await identity.RevokeAllSessionsAsync(user.Id, "user_disabled", null, ct);
    }

    public async Task<IReadOnlyList<UserSummary>> ListUsersAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var rows = await db.Users.AsNoTracking().OrderBy(u => u.NormalizedUsername).ToListAsync(ct);
        return rows.Select(u => new UserSummary(u.Id, u.Username, u.DisplayName, u.Role, u.InstitutionCode, u.Status,
            u.MustChangePassword, u.LockedUntil is { } l && l > now, u.LockedUntil, u.LastLoginAt,
            PasswordHasher.TryParse(u.PasswordHash, out var iterations, out _, out _) && iterations < PasswordHasher.CurrentIterations)).ToList();
    }

    /// <summary>Copies one legacy account. The legacy salted hash is kept as-is (verified, then upgraded at first sign-in).</summary>
    public async Task<ImportOutcome> ImportLegacyAsync(LegacyAccount account, string actor, bool dryRun, CancellationToken ct = default)
    {
        if (!IdentityRoles.All.Contains(account.Role)) throw new IdentityAdminException($"Account '{account.Username}' has unsupported role '{account.Role}'.");
        var normalized = IdentityService.Normalize(account.Username);
        if (await db.Users.AnyAsync(u => u.NormalizedUsername == normalized || u.Id == account.ActorId, ct)) return ImportOutcome.AlreadyExists;
        if (dryRun) return ImportOutcome.Created;
        var now = clock.GetUtcNow();
        db.Users.Add(new UserAccount
        {
            Id = account.ActorId, Username = account.Username.Trim(), NormalizedUsername = normalized,
            DisplayName = string.IsNullOrWhiteSpace(account.DisplayName) ? account.Username : account.DisplayName,
            DisplayRole = account.DisplayRole, Role = account.Role, InstitutionCode = account.InstitutionCode, HomePath = account.HomePath,
            Status = account.Disabled ? UserStatus.Disabled : UserStatus.Active,
            PasswordHash = PasswordHasher.FromLegacy(account.PasswordSalt, account.PasswordHash),
            PasswordChangedAt = now, MustChangePassword = true, CreatedAt = now, UpdatedAt = now, CreatedBy = actor,
        });
        db.LoginEvents.Add(Event(account.ActorId, normalized, LoginEventTypes.UserImported, now, actor));
        await db.SaveChangesAsync(ct);
        return ImportOutcome.Created;
    }

    private async Task<UserAccount> Require(string username, CancellationToken ct)
    {
        var normalized = IdentityService.Normalize(username);
        return await db.Users.SingleOrDefaultAsync(u => u.NormalizedUsername == normalized, ct)
            ?? throw new IdentityAdminException("No such user.");
    }

    private static LoginEvent Event(Guid userId, string username, string type, DateTimeOffset now, string actor) => new()
    {
        OccurredAt = now, UserId = userId, UsernameAttempted = username, EventType = type,
        Detail = System.Text.Json.JsonSerializer.Serialize(new { by = actor }),
    };
}
