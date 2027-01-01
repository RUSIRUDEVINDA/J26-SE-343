using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;
using StateLandGovernance.Identity.Domain;
using StateLandGovernance.Identity.Persistence;
using StateLandGovernance.Identity.Security;

namespace StateLandGovernance.Identity.Services;

/// <summary>Sign-in, refresh rotation, sign-out, change-password and session checks. Never logs secrets.</summary>
public sealed class IdentityService(
    AuthDbContext db, IAccessTokenIssuer issuer, IOptions<IdentityOptions> options, TimeProvider clock)
{
    private static readonly Lazy<string> DummyHash = new(PasswordHasher.CreateDummy);
    private readonly IdentityOptions settings = options.Value;

    public static string Normalize(string? username) => (username ?? "").Trim().ToLowerInvariant();

    public static string HomeFor(UserAccount user) =>
        !string.IsNullOrWhiteSpace(user.HomePath) ? user.HomePath
        : user.Role == IdentityRoles.Applicant ? "/"
        : user.InstitutionCode == "DS" ? "/workflow-governance/cases"
        : "/workflow-governance/my-requests";

    // ---- sign-in --------------------------------------------------------------------------------------------

    public async Task<SignInResult> SignInAsync(string? username, string? password, RequestContext ctx, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var normalized = Normalize(username);
        await using var tx = await BeginWorkUnitAsync(ct);
        var user = normalized.Length == 0 || normalized.Length > 100 ? null : await LockUserAsync(normalized, ct);

        // Unknown users run exactly the same hash work as known ones.
        var verification = PasswordHasher.Verify(password ?? "", user?.PasswordHash ?? DummyHash.Value);
        var passwordOk = user != null && verification != PasswordVerification.Failed;

        if (user == null)
        {
            AddEvent(null, normalized, LoginEventTypes.SignInFailure, ctx, now, new { reason = "unknown_user" });
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return new SignInResult(SignInStatus.InvalidCredentials);
        }

        if (user.LockedUntil is { } lockedUntil && lockedUntil > now)
        {
            AddEvent(user.Id, normalized, LoginEventTypes.SignInFailure, ctx, now, new { reason = "locked" });
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return new SignInResult(SignInStatus.LockedOut, RetryAfter: lockedUntil);
        }

        if (!passwordOk || user.Status != UserStatus.Active || user.EmailConfirmedAt == null)
        {
            if (user.Status == UserStatus.Active && passwordOk && user.EmailConfirmedAt == null)
            {
                AddEvent(user.Id, normalized, LoginEventTypes.SignInFailure, ctx, now, new { reason = "email_unverified" });
                user.UpdatedAt = now;
                await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
                return new SignInResult(SignInStatus.InvalidCredentials);
            }
            if (user.Status == UserStatus.Active) RegisterFailure(user, now, ctx);
            else AddEvent(user.Id, normalized, LoginEventTypes.SignInFailure, ctx, now, new { reason = "disabled" });
            user.UpdatedAt = now;
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            var locked = user.LockedUntil is { } l && l > now;
            return locked ? new SignInResult(SignInStatus.LockedOut, RetryAfter: user.LockedUntil)
                          : new SignInResult(SignInStatus.InvalidCredentials);
        }

        user.FailedLoginCount = 0; user.LockoutLevel = 0; user.LockedUntil = null;
        user.LastLoginAt = now; user.UpdatedAt = now;
        if (verification == PasswordVerification.OkNeedsUpgrade)
        {
            user.PasswordHash = PasswordHasher.Hash(password!);
            AddEvent(user.Id, normalized, LoginEventTypes.PasswordUpgraded, ctx, now, new { to_iterations = PasswordHasher.CurrentIterations });
        }
        var family = Guid.NewGuid();
        var (row, plain) = NewRefreshRow(user.Id, family, now, now.AddHours(settings.RefreshAbsoluteHours), null, ctx);
        db.RefreshTokens.Add(row);
        AddEvent(user.Id, normalized, LoginEventTypes.SignInSuccess, ctx, now, new { family = family });
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        var access = issuer.Issue(user, family, now, TimeSpan.FromMinutes(settings.AccessTokenMinutes));
        return new SignInResult(SignInStatus.Success, user, access, plain, row.ExpiresAt);
    }

    private void RegisterFailure(UserAccount user, DateTimeOffset now, RequestContext ctx)
    {
        user.FailedLoginCount++;
        AddEvent(user.Id, user.NormalizedUsername, LoginEventTypes.SignInFailure, ctx, now, new { reason = "bad_password", count = user.FailedLoginCount });
        if (user.FailedLoginCount < LockoutPolicy.Threshold) return;
        var duration = LockoutPolicy.DurationFor(user.LockoutLevel);
        user.LockedUntil = now + duration;
        user.LockoutLevel++;
        user.FailedLoginCount = 0;
        AddEvent(user.Id, user.NormalizedUsername, LoginEventTypes.Locked, ctx, now, new { minutes = (int)duration.TotalMinutes, level = user.LockoutLevel });
    }

    // ---- refresh --------------------------------------------------------------------------------------------

    public async Task<RefreshResult> RefreshAsync(string? presentedToken, RequestContext ctx, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        if (string.IsNullOrWhiteSpace(presentedToken) || presentedToken.Length > 200) return new RefreshResult(RefreshStatus.Rejected);
        var hash = Hash(presentedToken);
        await using var tx = await BeginWorkUnitAsync(ct);
        var row = await FindRefreshTokenByHashAsync(hash, ct);
        if (row == null) return new RefreshResult(RefreshStatus.Rejected);

        if (row.UsedAt != null)
        {
            // A rotated (already used) token came back: treat the whole family as stolen.
            await RevokeFamilyAsync(row.FamilyId, "reuse", now, ct);
            AddEvent(row.UserId, null, LoginEventTypes.RefreshReuseDetected, ctx, now, new { family = row.FamilyId });
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return new RefreshResult(RefreshStatus.ReuseDetected);
        }
        if (row.RevokedAt != null)
        {
            AddEvent(row.UserId, null, LoginEventTypes.RefreshRejected, ctx, now, new { reason = "revoked" });
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return new RefreshResult(RefreshStatus.Rejected);
        }

        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == row.UserId, ct);
        if (row.ExpiresAt <= now || row.AbsoluteExpiresAt <= now || user.Status != UserStatus.Active ||
            (user.LockedUntil is { } l && l > now))
        {
            AddEvent(user.Id, null, LoginEventTypes.RefreshRejected, ctx, now, new { reason = row.AbsoluteExpiresAt <= now || row.ExpiresAt <= now ? "expired" : "account_state" });
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return new RefreshResult(RefreshStatus.Rejected);
        }

        // Atomic claim: only one concurrent caller can mark this token used.
        var claimed = await TryClaimRefreshTokenAsync(row.Id, now, ct);
        if (!claimed)
        {
            // Lost the race. Re-read to tell "already rotated by someone else" (reuse) from "revoked meanwhile".
            var current = await db.RefreshTokens.AsNoTracking().SingleAsync(t => t.Id == row.Id, ct);
            if (current.UsedAt == null)
            {
                AddEvent(user.Id, null, LoginEventTypes.RefreshRejected, ctx, now, new { reason = "revoked" });
                await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
                return new RefreshResult(RefreshStatus.Rejected);
            }
            await RevokeFamilyAsync(row.FamilyId, "reuse", now, ct);
            AddEvent(user.Id, null, LoginEventTypes.RefreshReuseDetected, ctx, now, new { family = row.FamilyId, race = true });
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return new RefreshResult(RefreshStatus.ReuseDetected);
        }

        var (next, plain) = NewRefreshRow(user.Id, row.FamilyId, now, row.AbsoluteExpiresAt, row.Id, ctx);
        db.RefreshTokens.Add(next);
        await db.SaveChangesAsync(ct);
        await SetRefreshReplacedByAsync(row.Id, next.Id, ct);
        AddEvent(user.Id, null, LoginEventTypes.Refresh, ctx, now, new { family = row.FamilyId });
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        var access = issuer.Issue(user, row.FamilyId, now, TimeSpan.FromMinutes(settings.AccessTokenMinutes));
        return new RefreshResult(RefreshStatus.Success, user, access, plain, next.ExpiresAt);
    }

    // ---- sign-out / sessions --------------------------------------------------------------------------------

    public async Task<bool> SignOutAsync(Guid familyId, Guid userId, RequestContext ctx, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var revoked = await RevokeFamilyAsync(familyId, "sign_out", now, ct, userId);
        AddEvent(userId, null, LoginEventTypes.SignOut, ctx, now, new { family = familyId });
        await db.SaveChangesAsync(ct);
        SessionCache.Invalidate(familyId);
        return revoked > 0;
    }

    /// <summary>Revokes every refresh family of a user (admin reset, password change). Returns families touched.</summary>
    public async Task<int> RevokeAllSessionsAsync(Guid userId, string reason, Guid? exceptFamily, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var families = await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null && t.FamilyId != exceptFamily)
            .Select(t => t.FamilyId).Distinct().ToListAsync(ct);
        foreach (var family in families) { await RevokeFamilyAsync(family, reason, now, ct, userId); SessionCache.Invalidate(family); }
        return families.Count;
    }

    /// <summary>True when the access token's session family is live and the user is still active and unlocked.</summary>
    public async Task<bool> IsSessionActiveAsync(Guid familyId, Guid userId, string role, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var ttl = TimeSpan.FromSeconds(Math.Max(0, settings.SessionCacheSeconds));
        if (ttl > TimeSpan.Zero && SessionCache.TryGet(familyId, userId, role, now, out var cached)) return cached;
        var live = await db.RefreshTokens.AsNoTracking().AnyAsync(t => t.FamilyId == familyId && t.UserId == userId &&
            t.RevokedAt == null && t.AbsoluteExpiresAt > now, ct);
        var ok = live && await db.Users.AsNoTracking().AnyAsync(u => u.Id == userId && u.Status == UserStatus.Active &&
            u.Role == role && (u.LockedUntil == null || u.LockedUntil <= now), ct);
        if (ttl > TimeSpan.Zero) SessionCache.Set(familyId, userId, role, ok, now + ttl);
        return ok;
    }

    // ---- change password ------------------------------------------------------------------------------------

    public async Task<ChangePasswordResult> ChangePasswordAsync(
        Guid userId, string? current, string? next, Guid? currentFamily, RequestContext ctx, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        await using var tx = await BeginWorkUnitAsync(ct);
        var user = await FindUserForUpdateAsync(userId, ct);
        if (user == null) return new ChangePasswordResult(ChangePasswordStatus.NotFound);
        if (user.LockedUntil is { } lu && lu > now) return new ChangePasswordResult(ChangePasswordStatus.LockedOut, RetryAfter: lu);

        if (PasswordHasher.Verify(current ?? "", user.PasswordHash) == PasswordVerification.Failed)
        {
            RegisterFailure(user, now, ctx);
            AddEvent(user.Id, user.NormalizedUsername, LoginEventTypes.PasswordChangeFailed, ctx, now, new { reason = "wrong_current" });
            user.UpdatedAt = now;
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return user.LockedUntil is { } l && l > now
                ? new ChangePasswordResult(ChangePasswordStatus.LockedOut, RetryAfter: l)
                : new ChangePasswordResult(ChangePasswordStatus.WrongCurrentPassword);
        }

        var violation = PasswordPolicy.Validate(next, user.Username)
            ?? (next == current ? "The new password must differ from the current one." : null);
        if (violation != null)
        {
            AddEvent(user.Id, user.NormalizedUsername, LoginEventTypes.PasswordChangeFailed, ctx, now, new { reason = "policy" });
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return new ChangePasswordResult(ChangePasswordStatus.PolicyViolation, violation);
        }

        user.PasswordHash = PasswordHasher.Hash(next!);
        user.PasswordChangedAt = now; user.MustChangePassword = false; user.UpdatedAt = now;
        user.FailedLoginCount = 0; user.LockoutLevel = 0; user.LockedUntil = null;
        AddEvent(user.Id, user.NormalizedUsername, LoginEventTypes.PasswordChanged, ctx, now, new { });
        await db.SaveChangesAsync(ct);
        await RevokeAllSessionsAsync(user.Id, "password_changed", currentFamily, ct);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return new ChangePasswordResult(ChangePasswordStatus.Success);
    }

    public Task<UserAccount?> FindUserAsync(Guid id, CancellationToken ct = default) =>
        db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id, ct);

    // ---- helpers --------------------------------------------------------------------------------------------

    private async Task<UserAccount?> LockUserAsync(string normalized, CancellationToken ct)
    {
        if (UsesPostgresRowLocking())
        {
            var rows = await db.Users.FromSqlInterpolated(
                    $"select * from auth.users where normalized_username = {normalized} or normalized_email = {normalized} for update")
                .ToListAsync(ct);
            return rows.Count switch
            {
                0 => null,
                1 => rows[0],
                _ => throw new InvalidOperationException("Multiple accounts share the same login identifier."),
            };
        }

        var matches = await db.Users
            .Where(u => u.NormalizedUsername == normalized || u.NormalizedEmail == normalized)
            .ToListAsync(ct);
        return matches.Count switch
        {
            0 => null,
            1 => matches[0],
            _ => throw new InvalidOperationException("Multiple accounts share the same login identifier."),
        };
    }

    private async Task<UserAccount?> FindUserForUpdateAsync(Guid userId, CancellationToken ct)
    {
        if (UsesPostgresRowLocking())
        {
            return (await db.Users.FromSqlInterpolated($"select * from auth.users where id = {userId} for update").ToListAsync(ct))
                .SingleOrDefault();
        }

        return await db.Users.SingleOrDefaultAsync(u => u.Id == userId, ct);
    }

    private bool UsesPostgresRowLocking() =>
        !AuthDbContext.UseMongoStore
        && db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>MongoDB EF does not support <see cref="DatabaseFacade.BeginTransactionAsync"/>; Postgres sign-in/refresh use transactions for locking.</summary>
    private async Task<IdentityWorkUnit> BeginWorkUnitAsync(CancellationToken ct)
    {
        if (AuthDbContext.UseMongoStore) return IdentityWorkUnit.Empty;
        return new IdentityWorkUnit(await db.Database.BeginTransactionAsync(ct));
    }

    private readonly struct IdentityWorkUnit(IDbContextTransaction? transaction) : IAsyncDisposable
    {
        public static IdentityWorkUnit Empty => default;

        public Task CommitAsync(CancellationToken ct) =>
            transaction?.CommitAsync(ct) ?? Task.CompletedTask;

        public ValueTask DisposeAsync() =>
            transaction?.DisposeAsync() ?? ValueTask.CompletedTask;
    }

    private (RefreshToken Row, string Plain) NewRefreshRow(
        Guid userId, Guid family, DateTimeOffset now, DateTimeOffset absolute, Guid? rotatedFrom, RequestContext ctx)
    {
        var plain = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        var idle = now.AddMinutes(settings.RefreshIdleMinutes);
        return (new RefreshToken
        {
            Id = Guid.NewGuid(), UserId = userId, FamilyId = family, TokenHash = Hash(plain), IssuedAt = now,
            ExpiresAt = idle < absolute ? idle : absolute, AbsoluteExpiresAt = absolute, RotatedFromId = rotatedFrom,
            Ip = Trunc(ctx.Ip, 64), UserAgent = Trunc(ctx.UserAgent, 400),
        }, plain);
    }

    private async Task<int> RevokeFamilyAsync(Guid family, string reason, DateTimeOffset now, CancellationToken ct, Guid? userId = null)
    {
        var query = db.RefreshTokens.Where(t => t.FamilyId == family && t.RevokedAt == null);
        if (userId != null) query = query.Where(t => t.UserId == userId);
        int n;
        if (AuthDbContext.UseMongoStore)
        {
            var tokens = await query.ToListAsync(ct);
            foreach (var token in tokens)
            {
                token.RevokedAt = now;
                token.RevokedReason = reason;
            }
            if (tokens.Count > 0) await db.SaveChangesAsync(ct);
            n = tokens.Count;
        }
        else
        {
            n = await query.ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now).SetProperty(t => t.RevokedReason, reason), ct);
        }
        SessionCache.Invalidate(family);
        return n;
    }

    /// <summary>MongoDB EF does not translate byte[] equality reliably in LINQ; match in memory after a narrow scan.</summary>
    private async Task<RefreshToken?> FindRefreshTokenByHashAsync(byte[] hash, CancellationToken ct)
    {
        if (!AuthDbContext.UseMongoStore)
            return await db.RefreshTokens.AsNoTracking().SingleOrDefaultAsync(t => t.TokenHash == hash, ct);

        var candidates = await db.RefreshTokens.AsNoTracking()
            .Where(t => t.UsedAt == null && t.RevokedAt == null)
            .ToListAsync(ct);
        foreach (var candidate in candidates)
        {
            if (candidate.TokenHash.Length == hash.Length &&
                CryptographicOperations.FixedTimeEquals(candidate.TokenHash, hash))
                return candidate;
        }
        return null;
    }

    private async Task<bool> TryClaimRefreshTokenAsync(Guid id, DateTimeOffset now, CancellationToken ct)
    {
        if (!AuthDbContext.UseMongoStore)
            return await db.RefreshTokens
                .Where(t => t.Id == id && t.UsedAt == null && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, now), ct) == 1;

        var token = await db.RefreshTokens.SingleOrDefaultAsync(t => t.Id == id && t.UsedAt == null && t.RevokedAt == null, ct);
        if (token == null) return false;
        token.UsedAt = now;
        await db.SaveChangesAsync(ct);
        return true;
    }

    private async Task SetRefreshReplacedByAsync(Guid refreshId, Guid nextId, CancellationToken ct)
    {
        if (!AuthDbContext.UseMongoStore)
        {
            await db.RefreshTokens.Where(t => t.Id == refreshId)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.ReplacedById, nextId), ct);
            return;
        }

        var row = await db.RefreshTokens.SingleAsync(t => t.Id == refreshId, ct);
        row.ReplacedById = nextId;
        await db.SaveChangesAsync(ct);
    }

    private void AddEvent(Guid? userId, string? username, string type, RequestContext ctx, DateTimeOffset now, object detail) =>
        db.LoginEvents.Add(new LoginEvent
        {
            Id = LoginEventIds.New(),
            OccurredAt = now, UserId = userId, UsernameAttempted = Trunc(username, 100), EventType = type,
            Ip = Trunc(ctx.Ip, 64), UserAgent = Trunc(ctx.UserAgent, 400), CorrelationId = Trunc(ctx.CorrelationId, 100),
            Detail = System.Text.Json.JsonSerializer.Serialize(detail),
        });

    private static byte[] Hash(string token) => SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token));
    private static string? Trunc(string? v, int max) => v is null ? null : v.Length <= max ? v : v[..max];
}

/// <summary>Tiny in-process TTL cache for session checks; revocation in this process is immediate.</summary>
internal static class SessionCache
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, (Guid User, string Role, bool Ok, DateTimeOffset Until)> Entries = new();

    public static bool TryGet(Guid family, Guid user, string role, DateTimeOffset now, out bool ok)
    {
        ok = false;
        if (!Entries.TryGetValue(family, out var e) || e.Until <= now || e.User != user || e.Role != role) return false;
        ok = e.Ok; return true;
    }
    public static void Set(Guid family, Guid user, string role, bool ok, DateTimeOffset until) => Entries[family] = (user, role, ok, until);
    public static void Invalidate(Guid family) => Entries.TryRemove(family, out _);
    public static void Clear() => Entries.Clear();
}
