using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using StateLandGovernance.GovernanceIntelligence.Domain.Enums;
using StateLandGovernance.GovernanceIntelligence.Infrastructure.Persistence;
using StateLandGovernance.GovernanceIntelligence.Infrastructure.Repositories;
using Xunit;

namespace StateLandGovernance.UnitTests.GovernanceIntelligence;

/// <summary>
/// Proves on real PostgreSQL that GetPendingOutboxBatchAsync claims each outbox row for exactly one
/// processor, and that an expired lease makes a row claimable again. Each test creates its own
/// uniquely named database on the configured server (so it cannot collide with other PostgreSQL test
/// classes that migrate the shared test database) and drops it afterwards.
/// Requires COMPONENT4_TEST_POSTGRES_CONNECTION pointing at a database whose name starts with the
/// test prefix; the database created here reuses that prefix.
/// </summary>
[Trait("Category", "PostgresIntegration")]
[Collection("Component4Postgres")]
public sealed class GovernanceAuditAnchorOutboxClaimPostgresTests : IAsyncLifetime
{
    private const string EnvironmentVariableName = "COMPONENT4_TEST_POSTGRES_CONNECTION";
    private const string ExpectedDatabasePrefix = "component4_screening_test_";
    private const int RowCount = 60;
    private const int Processors = 4;

    private readonly MovableClock _clock = new(DateTimeOffset.UtcNow);
    private string _adminConnection = string.Empty;
    private string _databaseName = string.Empty;
    private string _connection = string.Empty;

    public async Task InitializeAsync()
    {
        var configured = Environment.GetEnvironmentVariable(EnvironmentVariableName);
        if (string.IsNullOrWhiteSpace(configured))
        {
            throw new InvalidOperationException(
                $"Missing test configuration: Environment variable '{EnvironmentVariableName}' must reference a dedicated " +
                $"PostgreSQL test database with name prefix '{ExpectedDatabasePrefix}'.");
        }

        var builder = new NpgsqlConnectionStringBuilder(configured);
        if (string.IsNullOrWhiteSpace(builder.Database) ||
            !builder.Database.StartsWith(ExpectedDatabasePrefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Safety check failed: the configured database name must start with '{ExpectedDatabasePrefix}'.");
        }

        _databaseName = $"{ExpectedDatabasePrefix}outbox_{Guid.NewGuid():N}";
        builder.Database = "postgres";
        _adminConnection = builder.ConnectionString;
        builder.Database = _databaseName;
        _connection = builder.ConnectionString;

        await using (var admin = new NpgsqlConnection(_adminConnection))
        {
            await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{_databaseName}\"", admin);
            await create.ExecuteNonQueryAsync();
        }

        await using var migrate = CreateDbContext();
        await migrate.Database.MigrateAsync();

        await using var seed = CreateDbContext();
        var store = new PostgresGovernanceAuditAnchorStore(seed, _clock);
        var engine = Enum.GetValues<EngineType>().First();
        for (var i = 0; i < RowCount; i++)
        {
            await store.EnqueueOutboxAsync(Guid.NewGuid(), new string('a', 64), engine);
        }
    }

    public async Task DisposeAsync()
    {
        // Only ever drops the database this instance created itself (name is prefix + guid).
        if (string.IsNullOrEmpty(_databaseName) || !_databaseName.StartsWith(ExpectedDatabasePrefix, StringComparison.Ordinal))
        {
            return;
        }

        NpgsqlConnection.ClearAllPools();
        await using var admin = new NpgsqlConnection(_adminConnection);
        await admin.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)", admin);
        await drop.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task ConcurrentProcessors_EachRowIsClaimedByExactlyOneProcessor()
    {
        var claimed = await DrainConcurrentlyAsync(Processors);

        Assert.Equal(RowCount, claimed.Count);
        Assert.Equal(RowCount, claimed.Distinct().Count());

        await using var verify = CreateDbContext();
        Assert.Equal(RowCount, await verify.GovernanceAuditAnchorOutbox.CountAsync(x => x.Status == 1));
    }

    [Fact]
    public async Task ClaimedRows_AreNotReclaimedInsideTheLease_ButAreAfterItExpires()
    {
        var first = await DrainConcurrentlyAsync(Processors);
        Assert.Equal(RowCount, first.Distinct().Count());

        await using (var context = CreateDbContext())
        {
            var insideLease = await new PostgresGovernanceAuditAnchorStore(context, _clock).GetPendingOutboxBatchAsync(100);
            Assert.Empty(insideLease);
        }

        // The lease is 2 minutes; a crashed worker's rows must come back, again to exactly one processor each.
        _clock.Advance(TimeSpan.FromMinutes(3));
        var second = await DrainConcurrentlyAsync(2);

        Assert.Equal(RowCount, second.Count);
        Assert.Equal(RowCount, second.Distinct().Count());
    }

    private async Task<List<Guid>> DrainConcurrentlyAsync(int processors)
    {
        using var gate = new Barrier(processors);
        var results = await Task.WhenAll(Enumerable.Range(0, processors).Select(_ => Task.Run(async () =>
        {
            // Own DbContext per processor, as separate API instances would have.
            await using var context = CreateDbContext();
            var store = new PostgresGovernanceAuditAnchorStore(context, _clock);
            var mine = new List<Guid>();
            gate.SignalAndWait();
            while (true)
            {
                var batch = await store.GetPendingOutboxBatchAsync(10);
                if (batch.Count == 0)
                {
                    return mine;
                }

                mine.AddRange(batch.Select(x => x.Id));
            }
        })));
        return results.SelectMany(x => x).ToList();
    }

    private GovernanceIntelligenceDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<GovernanceIntelligenceDbContext>();
        options.UseNpgsql(_connection, npgsql =>
        {
            npgsql.MigrationsAssembly(typeof(GovernanceIntelligenceDbContext).Assembly.GetName().Name);
            npgsql.MigrationsHistoryTable("__ef_migrations_history", GovernanceIntelligenceDbContext.SchemaName);
        });
        return new GovernanceIntelligenceDbContext(options.Options);
    }

    private sealed class MovableClock(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }
}
