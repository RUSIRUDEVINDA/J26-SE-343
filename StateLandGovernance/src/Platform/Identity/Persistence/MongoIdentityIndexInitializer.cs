using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MongoDB.Driver;

namespace StateLandGovernance.Identity.Persistence;

public sealed class MongoIdentityOptions
{
    public string DatabaseName { get; set; } = IdentityConnection.DefaultMongoDatabase;
}

public sealed class MongoIdentityIndexInitializer(
    IServiceProvider services,
    ILogger<MongoIdentityIndexInitializer> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!AuthDbContext.UseMongoStore) return;

        using var scope = services.CreateScope();
        var client = scope.ServiceProvider.GetService<IMongoClient>();
        var options = scope.ServiceProvider.GetService<Microsoft.Extensions.Options.IOptions<MongoIdentityOptions>>();
        if (client == null || options == null) return;

        var database = client.GetDatabase(options.Value.DatabaseName);

        await database.GetCollection<Domain.UserAccount>("users").Indexes.CreateManyAsync(
        [
            new CreateIndexModel<Domain.UserAccount>(
                Builders<Domain.UserAccount>.IndexKeys.Ascending(u => u.NormalizedUsername),
                new CreateIndexOptions { Unique = true, Name = "ux_users_normalized_username" }),
            new CreateIndexModel<Domain.UserAccount>(
                Builders<Domain.UserAccount>.IndexKeys.Ascending(u => u.NormalizedEmail),
                new CreateIndexOptions { Unique = true, Name = "ux_users_normalized_email" }),
        ],
            cancellationToken);

        await database.GetCollection<Domain.RefreshToken>("refresh_tokens").Indexes.CreateOneAsync(
            new CreateIndexModel<Domain.RefreshToken>(
                Builders<Domain.RefreshToken>.IndexKeys.Ascending(t => t.TokenHash),
                new CreateIndexOptions { Unique = true, Name = "ux_refresh_tokens_hash" }),
            cancellationToken: cancellationToken);

        logger.LogInformation("MongoDB identity indexes ensured on database {Database}.", options.Value.DatabaseName);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}