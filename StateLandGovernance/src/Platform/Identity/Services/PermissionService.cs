using Microsoft.EntityFrameworkCore;
using StateLandGovernance.Identity.Domain;
using StateLandGovernance.Identity.Persistence;

namespace StateLandGovernance.Identity.Services;

public sealed class PermissionService(AuthDbContext db, TimeProvider clock)
{
    public async Task<IReadOnlyList<string>> GetActivePermissionsAsync(Guid userId, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var rows = await db.UserPermissions.AsNoTracking()
            .Where(p => p.UserId == userId && p.RevokedAt == null && (p.ExpiresAt == null || p.ExpiresAt > now))
            .Select(p => p.Permission)
            .ToListAsync(ct);
        if (rows.Contains(PlatformPermissions.Admin))
            return PlatformPermissions.All.ToList();
        return rows.Distinct(StringComparer.Ordinal).OrderBy(p => p, StringComparer.Ordinal).ToList();
    }

    public async Task GrantAsync(Guid userId, string permission, string grantedBy, CancellationToken ct = default)
    {
        if (!PlatformPermissions.IsValid(permission))
            throw new IdentityAdminException($"Unknown permission '{permission}'.");
        var now = clock.GetUtcNow();
        var existing = await db.UserPermissions.SingleOrDefaultAsync(
            p => p.UserId == userId && p.Permission == permission && p.RevokedAt == null, ct);
        if (existing != null) return;

        db.UserPermissions.Add(new UserPermission
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Permission = permission,
            GrantedAt = now,
            GrantedBy = grantedBy,
        });
        db.LoginEvents.Add(Audit(userId, LoginEventTypes.PermissionGranted, now, grantedBy, permission));
        await db.SaveChangesAsync(ct);
    }

    public async Task GrantManyAsync(Guid userId, IEnumerable<string> permissions, string grantedBy, CancellationToken ct = default)
    {
        foreach (var permission in permissions.Distinct(StringComparer.Ordinal))
            await GrantAsync(userId, permission, grantedBy, ct);
    }

    public async Task RevokeAsync(Guid userId, string permission, string revokedBy, CancellationToken ct = default)
    {
        var row = await db.UserPermissions.SingleOrDefaultAsync(
            p => p.UserId == userId && p.Permission == permission && p.RevokedAt == null, ct);
        if (row == null) return;
        var now = clock.GetUtcNow();
        row.RevokedAt = now;
        row.RevokedBy = revokedBy;
        db.LoginEvents.Add(Audit(userId, LoginEventTypes.PermissionRevoked, now, revokedBy, permission));
        await db.SaveChangesAsync(ct);
    }

    public async Task SetPermissionsAsync(Guid userId, IReadOnlyCollection<string> desired, string actor, CancellationToken ct = default)
    {
        foreach (var p in desired)
            if (!PlatformPermissions.IsValid(p)) throw new IdentityAdminException($"Unknown permission '{p}'.");
        var current = await db.UserPermissions.Where(p => p.UserId == userId && p.RevokedAt == null).ToListAsync(ct);
        var desiredSet = desired.Where(PlatformPermissions.IsValid).ToHashSet(StringComparer.Ordinal);
        foreach (var row in current.Where(r => !desiredSet.Contains(r.Permission)))
            await RevokeAsync(userId, row.Permission, actor, ct);
        foreach (var p in desiredSet.Except(current.Select(c => c.Permission)))
            await GrantAsync(userId, p, actor, ct);
    }

    public bool HasPermission(IReadOnlyCollection<string> active, string permission) =>
        active.Contains(PlatformPermissions.Admin) ||
        active.Contains(permission, StringComparer.Ordinal);

    private static LoginEvent Audit(Guid userId, string type, DateTimeOffset now, string actor, string permission) => new()
    {
        Id = LoginEventIds.New(),
        OccurredAt = now,
        UserId = userId,
        EventType = type,
        Detail = System.Text.Json.JsonSerializer.Serialize(new { by = actor, permission }),
    };
}