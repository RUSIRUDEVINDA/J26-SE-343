using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using MongoDB.Driver;
using MongoDB.EntityFrameworkCore.Extensions;

namespace StateLandGovernance.Identity.Persistence;

public static class IdentityConnection
{
    public const string MongoUriEnvironmentVariable = "IDENTITY_MONGODB_URI";
    public const string DefaultMongoDatabase = "state_land_identity";

    public static bool IsMongoConnectionString(string connectionString) =>
        connectionString.StartsWith("mongodb://", StringComparison.OrdinalIgnoreCase)
        || connectionString.StartsWith("mongodb+srv://", StringComparison.OrdinalIgnoreCase);

    public static string? ResolveMongoUri(IConfiguration? configuration = null)
    {
        var fromEnv = Environment.GetEnvironmentVariable(MongoUriEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(fromEnv)) return fromEnv.Trim();
        var fromConfig = configuration?["ConnectionStrings:IdentityMongo"];
        return string.IsNullOrWhiteSpace(fromConfig) ? null : fromConfig.Trim();
    }

    public static string? ResolvePostgresConnection(IConfiguration? configuration = null)
    {
        var connection = configuration?["ConnectionStrings:Identity"]
            ?? Environment.GetEnvironmentVariable("IDENTITY_CONNECTION");
        if (!string.IsNullOrWhiteSpace(connection) && !IsMongoConnectionString(connection))
            return connection.Trim();
        return null;
    }

    public static (string ConnectionUri, string DatabaseName) ParseMongo(string connectionUri)
    {
        var url = MongoUrl.Create(connectionUri);
        var database = url.DatabaseName;
        if (string.IsNullOrWhiteSpace(database))
            database = DefaultMongoDatabase;
        return (connectionUri, database);
    }

    public static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString)
    {
        if (IsMongoConnectionString(connectionString))
        {
            AuthDbContext.UseMongoStore = true;
            var (uri, database) = ParseMongo(connectionString);
            options.UseMongoDB(uri, database);
            return;
        }

        AuthDbContext.UseMongoStore = false;
        options.UseNpgsql(connectionString, AuthDbContext.ConfigureNpgsql);
    }
}