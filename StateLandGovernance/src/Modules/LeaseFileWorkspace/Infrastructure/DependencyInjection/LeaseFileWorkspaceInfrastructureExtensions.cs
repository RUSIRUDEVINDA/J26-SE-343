using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using StateLandGovernance.LeaseFileWorkspace.Application;
using StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence;

namespace StateLandGovernance.LeaseFileWorkspace.Infrastructure.DependencyInjection;

public static class LeaseFileWorkspaceInfrastructureExtensions
{
    public static IServiceCollection AddLeaseFileWorkspaceInfrastructure(
        this IServiceCollection services)
    {
        var connectionString = Environment.GetEnvironmentVariable("LAND_INTELLIGENCE_CONNECTION")
            ?? throw new InvalidOperationException(
                "Set LAND_INTELLIGENCE_CONNECTION in .env at the repository root.");

        services.AddDbContext<LeaseFileWorkspaceDbContext>(options =>
            options.UseNpgsql(
                connectionString,
                npgsql => npgsql
                    .MigrationsHistoryTable(
                        "__ef_migrations_history",
                        LeaseFileWorkspaceDbContext.SchemaName)
                    .MigrationsAssembly(
                        typeof(LeaseFileWorkspaceDbContext).Assembly.GetName().Name)));

        services.AddScoped<ILeaseFileWorkspaceService, LeaseFileWorkspaceService>();

        return services;
    }

    public static async Task UseLeaseFileWorkspaceMigrationsAsync(
        this IHost host,
        CancellationToken cancellationToken = default)
    {
        if (!host.Services.GetRequiredService<IHostEnvironment>().IsDevelopment())
        {
            return;
        }

        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LeaseFileWorkspaceDbContext>();
        await db.Database.MigrateAsync(cancellationToken);
        await LeaseFileWorkspaceSeeder.SeedAsync(db, cancellationToken);
    }
}