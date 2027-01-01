using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using StateLandGovernance.Identity.Domain;
using StateLandGovernance.Identity.Persistence;
using StateLandGovernance.Identity.Services;

namespace StateLandGovernance.UnitTests.Identity;

public sealed class FakeClock(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset now = start;
    public override DateTimeOffset GetUtcNow() => now;
    public void Advance(TimeSpan by) => now += by;
}

/// <summary>Deterministic issuer so service tests do not depend on the host's JWT configuration.</summary>
public sealed class FakeIssuer : IAccessTokenIssuer
{
    public AccessToken Issue(UserAccount user, Guid familyId, DateTimeOffset now, TimeSpan lifetime) =>
        new($"fake.{user.Id:N}.{familyId:N}", now + lifetime);
}

/// <summary>Skips a test when no PostgreSQL server connection is supplied (IDENTITY_TEST_SERVER_CONNECTION).</summary>
public sealed class RequiresPostgresFactAttribute : FactAttribute
{
    public RequiresPostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(PostgresFixture.ServerEnv)))
            Skip = $"Set {PostgresFixture.ServerEnv} to a server connection (maintenance database) to run database tests.";
    }
}

/// <summary>Creates one throw-away database named slg_identity_test_&lt;random&gt;, migrates it, and drops it afterwards.</summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    public const string ServerEnv = "IDENTITY_TEST_SERVER_CONNECTION";
    public string DatabaseName { get; } = Environment.GetEnvironmentVariable("IDENTITY_TEST_DATABASE_NAME") is { Length: > 0 } n && n.StartsWith("slg_identity_test_", StringComparison.Ordinal)
        ? n + "_" + Guid.NewGuid().ToString("N")[..6] : "slg_identity_test_" + Guid.NewGuid().ToString("N")[..8];
    private bool created;
    public string ConnectionString { get; private set; } = "";
    private string? server;

    public async Task InitializeAsync()
    {
        server = Environment.GetEnvironmentVariable(ServerEnv);
        if (string.IsNullOrWhiteSpace(server)) return;
        await using (var admin = new NpgsqlConnection(server))
        {
            await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{DatabaseName}\"", admin);
            await create.ExecuteNonQueryAsync();
            created = true; // only a database this fixture created is ever dropped
        }
        ConnectionString = new NpgsqlConnectionStringBuilder(server) { Database = DatabaseName, Pooling = false }.ConnectionString;
        await using var db = NewContext();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (string.IsNullOrWhiteSpace(server) || !created) return;
        NpgsqlConnection.ClearAllPools();
        await using var admin = new NpgsqlConnection(server);
        await admin.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{DatabaseName}\" WITH (FORCE)", admin);
        await drop.ExecuteNonQueryAsync();
    }

    public AuthDbContext NewContext() => new(new DbContextOptionsBuilder<AuthDbContext>()
        .UseNpgsql(ConnectionString, AuthDbContext.ConfigureNpgsql).Options);
}

public sealed class Harness(PostgresFixture fixture, DateTimeOffset? start = null)
{
    public FakeClock Clock { get; } = new(start ?? new DateTimeOffset(2027, 1, 4, 9, 0, 0, TimeSpan.Zero));
    public IdentityOptions Options { get; } = new() { Mode = IdentityMode.Dual, SessionCacheSeconds = 0 };
    /// <summary>Throw-away secret that exists only inside the test process (never a literal in source).</summary>
    public static string Secret() => "Pw-" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
    public static readonly string GoodPassword = Secret();

    public (AuthDbContext Db, IdentityService Identity, IdentityAdministration Admin) Scope()
    {
        var db = fixture.NewContext();
        var identity = new IdentityService(db, new FakeIssuer(), Microsoft.Extensions.Options.Options.Create(Options), Clock);
        var permissions = new PermissionService(db, Clock);
        return (db, identity, new IdentityAdministration(db, identity, permissions, Clock));
    }

    public async Task<string> NewUserAsync(string role = IdentityRoles.Officer, string? institution = "DS", string? password = null)
    {
        var name = "u" + Guid.NewGuid().ToString("N")[..10];
        var (db, _, admin) = Scope();
        await using (db) await admin.CreateUserAsync(new NewUser(null, name, "Test " + name, role, role == IdentityRoles.Officer ? institution : null), password ?? GoodPassword, "test");
        return name;
    }

    public static string NewName() => "u" + Guid.NewGuid().ToString("N")[..10];
}
