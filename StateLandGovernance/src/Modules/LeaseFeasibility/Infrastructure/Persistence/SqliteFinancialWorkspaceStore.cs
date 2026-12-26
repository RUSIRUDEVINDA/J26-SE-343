using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using StateLandGovernance.LeaseFeasibility.Application.Interfaces;

namespace StateLandGovernance.LeaseFeasibility.Infrastructure.Persistence;

/// <summary>
/// Local file database, so the Component 2 profile keeps working without the other modules' PostgreSQL setup.
/// Set LeaseFeasibility:WorkspaceDatabasePath to move the file. The default is outside the repository.
/// </summary>
public sealed class SqliteFinancialWorkspaceStore : IFinancialWorkspaceStore
{
    private readonly string _connectionString;

    public SqliteFinancialWorkspaceStore(IConfiguration configuration)
        : this(configuration["LeaseFeasibility:WorkspaceDatabasePath"] is { Length: > 0 } configured ? configured : DefaultPath)
    {
    }

    public SqliteFinancialWorkspaceStore(string databasePath)
    {
        var path = Path.GetFullPath(databasePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // The file holds personal financial values: only the current account may read it.
        if (!File.Exists(path))
        {
            var options = new FileStreamOptions { Mode = FileMode.OpenOrCreate, Access = FileAccess.Write, Share = FileShare.ReadWrite };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using var created = new FileStream(path, options);
        }

        _connectionString = new SqliteConnectionStringBuilder { DataSource = path }.ToString();
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS financial_workspaces (
                id TEXT PRIMARY KEY,
                state_json TEXT NOT NULL,
                saved_at TEXT NOT NULL)
            """;
        command.ExecuteNonQuery();
    }

    private static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create),
        "StateLandGovernance", "component-2-workspaces.db");

    public async Task<string?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT state_json FROM financial_workspaces WHERE id = $id";
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        return await command.ExecuteScalarAsync(cancellationToken) as string;
    }

    public async Task SaveAsync(Guid id, string stateJson, DateTimeOffset savedAt, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO financial_workspaces (id, state_json, saved_at) VALUES ($id, $state, $savedAt)
            ON CONFLICT (id) DO UPDATE SET state_json = excluded.state_json, saved_at = excluded.saved_at
            """;
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        command.Parameters.AddWithValue("$state", stateJson);
        command.Parameters.AddWithValue("$savedAt", savedAt.ToUniversalTime().ToString("O"));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
