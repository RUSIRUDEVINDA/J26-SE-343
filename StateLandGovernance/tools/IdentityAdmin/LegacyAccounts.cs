using System.Text.Json;
using Npgsql;
using StateLandGovernance.Identity.Services;

namespace IdentityAdmin;

public sealed record LegacyMismatch(string Username, Guid DatabaseId, Guid JsonId);

public static class LegacyAccounts
{
    /// <summary>Reads portal_auth.accounts (read-only) from the legacy portal database.</summary>
    public static async Task<IReadOnlyList<LegacyAccount>> ReadPortalDatabaseAsync(string connectionString, CancellationToken ct)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync(ct);
        await using (var ro = new NpgsqlCommand("SET default_transaction_read_only = on", conn)) await ro.ExecuteNonQueryAsync(ct);
        await using var cmd = new NpgsqlCommand("select \"ActorId\", \"Username\", \"ProfileJson\" from portal_auth.accounts order by \"Username\"", conn);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var result = new List<LegacyAccount>();
        while (await reader.ReadAsync(ct)) result.Add(Parse(reader.GetGuid(0), reader.GetString(1), reader.GetString(2)));
        return result;
    }

    public static LegacyAccount Parse(Guid actorId, string username, string profileJson)
    {
        using var doc = JsonDocument.Parse(profileJson);
        var p = doc.RootElement;
        string? Str(string name) => p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        var disabled = (p.TryGetProperty("IsActive", out var active) && active.ValueKind != JsonValueKind.True) ||
                       (p.TryGetProperty("Disabled", out var dis) && dis.ValueKind != JsonValueKind.False);
        return new LegacyAccount(
            actorId, username, Str("DisplayName") ?? username, Str("DisplayRole"), Str("TokenRole") ?? "",
            string.IsNullOrWhiteSpace(Str("Institution")) ? null : Str("Institution"), Str("Home"),
            Str("PasswordSalt") ?? "", Str("PasswordHash") ?? "", disabled);
    }

    /// <summary>Username -> ActorId from development-accounts.local.json (LocalDevelopmentSignIn:Accounts). No secrets are read.</summary>
    public static IReadOnlyDictionary<string, Guid> ReadJsonActorIds(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { AllowTrailingCommas = true });
        var map = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        if (doc.RootElement.TryGetProperty("LocalDevelopmentSignIn", out var section) && section.TryGetProperty("Accounts", out var accounts))
            foreach (var a in accounts.EnumerateArray())
                if (a.TryGetProperty("Username", out var u) && a.TryGetProperty("ActorId", out var id) &&
                    Guid.TryParse(id.GetString(), out var guid) && u.GetString() is { } name) map[name] = guid;
        return map;
    }

    public static IReadOnlyList<LegacyMismatch> FindMismatches(IEnumerable<LegacyAccount> database, IReadOnlyDictionary<string, Guid> json) =>
        database.Where(a => json.TryGetValue(a.Username, out var other) && other != a.ActorId)
            .Select(a => new LegacyMismatch(a.Username, a.ActorId, json[a.Username])).ToList();
}
