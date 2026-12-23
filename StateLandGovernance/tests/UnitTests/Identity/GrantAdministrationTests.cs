using IdentityAdmin;
using Npgsql;
using System.Text.Json.Nodes;

namespace StateLandGovernance.UnitTests.Identity;

public sealed class GrantAdministrationTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);

    private async Task<NpgsqlConnection> OpenAsync()
    {
        var conn = new NpgsqlConnection(fixture.ConnectionString);
        await conn.OpenAsync();
        await using var ddl = new NpgsqlCommand("""
            create schema if not exists workflow_governance;
            create table if not exists workflow_governance.case_assignments ("CaseId" uuid primary key, "Revision" integer not null, "StateJson" jsonb not null);
            delete from workflow_governance.case_assignments;
            """, conn);
        await ddl.ExecuteNonQueryAsync();
        return conn;
    }

    private static async Task SeedAsync(NpgsqlConnection conn, Guid caseId, Guid actor, DateTimeOffset until, bool revoked = false)
    {
        var grant = new JsonObject
        {
            ["id"] = Guid.NewGuid().ToString(), ["actorId"] = actor.ToString(), ["officeCode"] = "DEVELOPMENT_DS",
            ["validFrom"] = until.AddDays(-30).ToString("o"), ["validUntil"] = until.ToString("o"),
            ["revokedAt"] = revoked ? Now.AddDays(-1).ToString("o") : null,
        };
        var state = new JsonObject { ["caseId"] = caseId.ToString(), ["active"] = grant.DeepClone(), ["history"] = new JsonArray(grant.DeepClone()) };
        await using var cmd = new NpgsqlCommand("insert into workflow_governance.case_assignments values (@c, 1, @s::jsonb)", conn);
        cmd.Parameters.AddWithValue("c", caseId); cmd.Parameters.AddWithValue("s", state.ToJsonString());
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<(int Revision, JsonNode State)> ReadAsync(NpgsqlConnection conn, Guid caseId)
    {
        await using var cmd = new NpgsqlCommand("select \"Revision\", \"StateJson\"::text from workflow_governance.case_assignments where \"CaseId\" = @c", conn);
        cmd.Parameters.AddWithValue("c", caseId);
        await using var r = await cmd.ExecuteReaderAsync(); await r.ReadAsync();
        return (r.GetInt32(0), JsonNode.Parse(r.GetString(1))!);
    }

    private GrantAdministration Admin() => new(fixture.ConnectionString, new FixedClock(Now));
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }

    [RequiresPostgresFact]
    public async Task List_ShowsOnlyTheActorsGrants_WithExpiryState()
    {
        await using var conn = await OpenAsync();
        var actor = Guid.NewGuid(); var c1 = Guid.NewGuid(); var c2 = Guid.NewGuid(); var other = Guid.NewGuid();
        await SeedAsync(conn, c1, actor, Now.AddDays(-27)); await SeedAsync(conn, c2, actor, Now.AddDays(10)); await SeedAsync(conn, Guid.NewGuid(), other, Now.AddDays(10));
        var rows = await Admin().ListAsync(actor);
        Assert.Equal(2, rows.Count);
        Assert.False(rows.Single(r => r.CaseId == c1).IsActiveAt(Now));
        Assert.True(rows.Single(r => r.CaseId == c2).IsActiveAt(Now));
    }

    [RequiresPostgresFact]
    public async Task DryRun_ReportsTheChange_ButWritesNothing()
    {
        await using var conn = await OpenAsync();
        var actor = Guid.NewGuid(); var c = Guid.NewGuid();
        await SeedAsync(conn, c, actor, Now.AddDays(-27));
        var changes = await Admin().ExtendAsync(actor, 30, null, apply: false);
        Assert.Single(changes); Assert.Null(changes[0].Skipped); Assert.Equal(Now.AddDays(30), changes[0].NewValidUntil);
        var (rev, _) = await ReadAsync(conn, c);
        Assert.Equal(1, rev);
        Assert.Equal(Now.AddDays(-27), (await Admin().ListAsync(actor)).Single().ValidUntil);
    }

    [RequiresPostgresFact]
    public async Task Apply_ExtendsFromNowForExpired_FromExpiryForActive_BumpsRevision_AndUpdatesHistory()
    {
        await using var conn = await OpenAsync();
        var actor = Guid.NewGuid(); var expired = Guid.NewGuid(); var live = Guid.NewGuid();
        await SeedAsync(conn, expired, actor, Now.AddDays(-27)); await SeedAsync(conn, live, actor, Now.AddDays(10));
        await Admin().ExtendAsync(actor, 30, null, apply: true);
        var rows = (await Admin().ListAsync(actor)).ToDictionary(r => r.CaseId);
        Assert.Equal(Now.AddDays(30), rows[expired].ValidUntil);   // expired: counted from now
        Assert.Equal(Now.AddDays(40), rows[live].ValidUntil);      // still valid: added to the expiry
        var (rev, state) = await ReadAsync(conn, expired);
        Assert.Equal(2, rev);
        Assert.Equal(DateTimeOffset.Parse(state["active"]!["validUntil"]!.GetValue<string>()), DateTimeOffset.Parse(state["history"]![0]!["validUntil"]!.GetValue<string>()));
    }

    [RequiresPostgresFact]
    public async Task OnlyTheSelectedCases_AreChanged_AndOtherActorsAreUntouched()
    {
        await using var conn = await OpenAsync();
        var actor = Guid.NewGuid(); var picked = Guid.NewGuid(); var skipped = Guid.NewGuid(); var other = Guid.NewGuid();
        await SeedAsync(conn, picked, actor, Now.AddDays(-1)); await SeedAsync(conn, skipped, actor, Now.AddDays(-1)); await SeedAsync(conn, other, Guid.NewGuid(), Now.AddDays(-1));
        await Admin().ExtendAsync(actor, 7, new HashSet<Guid> { picked }, apply: true);
        Assert.Equal(1, (await ReadAsync(conn, skipped)).Revision);
        Assert.Equal(1, (await ReadAsync(conn, other)).Revision);
        Assert.Equal(2, (await ReadAsync(conn, picked)).Revision);
    }

    [RequiresPostgresFact]
    public async Task RevokedGrants_AreNeverExtended_AndTheCapIsEnforced()
    {
        await using var conn = await OpenAsync();
        var actor = Guid.NewGuid(); var revoked = Guid.NewGuid(); var far = Guid.NewGuid();
        await SeedAsync(conn, revoked, actor, Now.AddDays(-5), revoked: true); await SeedAsync(conn, far, actor, Now.AddDays(300));
        var changes = await Admin().ExtendAsync(actor, 100, null, apply: true);
        Assert.All(changes, c => Assert.NotNull(c.Skipped));
        Assert.Equal(1, (await ReadAsync(conn, revoked)).Revision);
        Assert.Equal(1, (await ReadAsync(conn, far)).Revision);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    [InlineData(366)]
    public async Task DaysOutsideOneToThreeSixtyFive_AreRefused_BeforeAnyDatabaseAccess(int days) =>
        await Assert.ThrowsAsync<CliUsageException>(() => new GrantAdministration("Host=invalid-host-never-contacted", TimeProvider.System).ExtendAsync(Guid.NewGuid(), days, null, apply: true));

    [Fact]
    public void ExtendGrants_RequiresExplicitDays_AndYesIsAFlagNotADefault()
    {
        var options = CliArguments.Parse(["extend-grants", "--actor-id", Guid.NewGuid().ToString(), "--days", "30"]);
        Assert.DoesNotContain("yes", options.Flags);
        Assert.Throws<CliUsageException>(() => CliArguments.Parse(["extend-grants", "--actor-id", "x", "--yes", "--password", "no"]));
    }
}
