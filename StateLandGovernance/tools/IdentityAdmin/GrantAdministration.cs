using System.Text.Json.Nodes;
using Npgsql;
using NpgsqlTypes;

namespace IdentityAdmin;

public sealed record GrantRow(Guid CaseId, int Revision, Guid GrantId, Guid ActorId, string OfficeCode,
    DateTimeOffset ValidFrom, DateTimeOffset ValidUntil, DateTimeOffset? RevokedAt)
{
    public bool Revoked => RevokedAt != null;
    public bool IsActiveAt(DateTimeOffset now) => !Revoked && ValidFrom <= now && ValidUntil > now;
}

public sealed record GrantChange(GrantRow Grant, DateTimeOffset NewValidUntil, string? Skipped);

/// <summary>
/// Lists and extends the persisted case reviewer grants (workflow_governance.case_assignments.StateJson, jsonb) of one actor.
/// Edits the JSON in place (only validUntil of the active grant and the same grant inside history) and bumps Revision
/// with an optimistic check. Never touches revoked grants. Reads and writes only that one table.
/// </summary>
public sealed class GrantAdministration(string connectionString, TimeProvider clock)
{
    public const int MaxDays = 365;

    public async Task<IReadOnlyList<GrantRow>> ListAsync(Guid actorId, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync(ct);
        return await ReadAsync(conn, null, actorId, ct);
    }

    /// <param name="apply">false (default) changes nothing and only reports.</param>
    public async Task<IReadOnlyList<GrantChange>> ExtendAsync(Guid actorId, int days, IReadOnlySet<Guid>? onlyCases, bool apply, CancellationToken ct = default)
    {
        if (days < 1 || days > MaxDays) throw new CliUsageException($"--days must be between 1 and {MaxDays}.");
        var now = clock.GetUtcNow();
        var limit = now.AddDays(MaxDays);
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        var rows = await ReadAsync(conn, tx, actorId, ct);
        var changes = new List<GrantChange>();
        foreach (var row in rows)
        {
            if (onlyCases != null && !onlyCases.Contains(row.CaseId)) continue;
            if (row.Revoked) { changes.Add(new(row, row.ValidUntil, "revoked grants are never extended")); continue; }
            var next = (row.ValidUntil > now ? row.ValidUntil : now).AddDays(days);
            if (next > limit) { changes.Add(new(row, row.ValidUntil, $"would exceed {MaxDays} days from now")); continue; }
            changes.Add(new(row, next, null));
        }
        if (apply)
            foreach (var change in changes.Where(c => c.Skipped == null))
                await UpdateAsync(conn, tx, change, ct);
        if (apply) await tx.CommitAsync(ct); else await tx.RollbackAsync(ct);
        return changes;
    }

    private static async Task<IReadOnlyList<GrantRow>> ReadAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, Guid actorId, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("select \"CaseId\", \"Revision\", \"StateJson\"::text from workflow_governance.case_assignments order by \"CaseId\"", conn, tx);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var result = new List<GrantRow>();
        while (await reader.ReadAsync(ct))
        {
            var state = JsonNode.Parse(reader.GetString(2));
            if (state?["active"] is not JsonObject active || !Guid.TryParse(active["actorId"]?.GetValue<string>(), out var actor) || actor != actorId) continue;
            result.Add(new GrantRow(reader.GetGuid(0), reader.GetInt32(1), Guid.Parse(active["id"]!.GetValue<string>()), actor,
                active["officeCode"]?.GetValue<string>() ?? "", DateTimeOffset.Parse(active["validFrom"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture),
                DateTimeOffset.Parse(active["validUntil"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture),
                active["revokedAt"] is { } r && r.GetValueKind() == System.Text.Json.JsonValueKind.String ? DateTimeOffset.Parse(r.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture) : null));
        }
        return result;
    }

    private static async Task UpdateAsync(NpgsqlConnection conn, NpgsqlTransaction tx, GrantChange change, CancellationToken ct)
    {
        string json;
        await using (var read = new NpgsqlCommand("select \"StateJson\"::text from workflow_governance.case_assignments where \"CaseId\" = @c and \"Revision\" = @r for update", conn, tx))
        {
            read.Parameters.AddWithValue("c", change.Grant.CaseId); read.Parameters.AddWithValue("r", change.Grant.Revision);
            json = (string?)await read.ExecuteScalarAsync(ct) ?? throw new IdentityAdmin.CliUsageException($"Case {change.Grant.CaseId} changed while editing; nothing was written for it. Run again.");
        }
        var state = JsonNode.Parse(json)!;
        var stamp = change.NewValidUntil.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
        state["active"]!["validUntil"] = stamp;
        if (state["history"] is JsonArray history)
            foreach (var entry in history.OfType<JsonObject>().Where(e => e["id"]?.GetValue<string>() == change.Grant.GrantId.ToString("D")))
                entry["validUntil"] = stamp;
        if (state["revision"] is not null) state["revision"] = change.Grant.Revision + 1;
        await using var write = new NpgsqlCommand("update workflow_governance.case_assignments set \"StateJson\" = @j, \"Revision\" = \"Revision\" + 1 where \"CaseId\" = @c and \"Revision\" = @r", conn, tx);
        write.Parameters.Add(new NpgsqlParameter("j", NpgsqlDbType.Jsonb) { Value = state.ToJsonString() });
        write.Parameters.AddWithValue("c", change.Grant.CaseId); write.Parameters.AddWithValue("r", change.Grant.Revision);
        if (await write.ExecuteNonQueryAsync(ct) != 1) throw new CliUsageException($"Case {change.Grant.CaseId} changed while editing; nothing was written.");
    }
}
