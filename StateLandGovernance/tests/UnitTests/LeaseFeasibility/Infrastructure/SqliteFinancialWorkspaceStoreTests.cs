using Microsoft.Data.Sqlite;
using StateLandGovernance.LeaseFeasibility.Infrastructure.Persistence;

namespace StateLandGovernance.UnitTests.LeaseFeasibility.Infrastructure;

public sealed class SqliteFinancialWorkspaceStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "component-2-" + Guid.NewGuid().ToString("N"));
    private string DatabasePath => Path.Combine(_folder, "nested", "workspaces.db");

    [Fact]
    public async Task SavedStateSurvivesARestartAndIsReplacedByTheNextSave()
    {
        var id = Guid.NewGuid();
        await new SqliteFinancialWorkspaceStore(DatabasePath).SaveAsync(id, """{"draft":"first"}""", DateTimeOffset.UtcNow);
        var reopened = new SqliteFinancialWorkspaceStore(DatabasePath);
        Assert.Equal("""{"draft":"first"}""", await reopened.GetAsync(id));

        await reopened.SaveAsync(id, """{"draft":"දෙවන"}""", DateTimeOffset.UtcNow);
        Assert.Equal("""{"draft":"දෙවන"}""", await reopened.GetAsync(id));
    }

    [Fact]
    public async Task WorkspacesAreSeparateAndUnknownIdsReturnNothing()
    {
        var store = new SqliteFinancialWorkspaceStore(DatabasePath);
        await store.SaveAsync(Guid.NewGuid(), "{}", DateTimeOffset.UtcNow);
        Assert.Null(await store.GetAsync(Guid.NewGuid()));
    }

    [Fact]
    public void DatabaseFileIsPrivateToTheCurrentAccount()
    {
        if (OperatingSystem.IsWindows()) return;
        _ = new SqliteFinancialWorkspaceStore(DatabasePath);
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(DatabasePath));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }
}
