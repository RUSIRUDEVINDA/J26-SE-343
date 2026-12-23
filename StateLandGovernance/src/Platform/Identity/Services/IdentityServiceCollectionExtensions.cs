using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StateLandGovernance.Identity.Persistence;

namespace StateLandGovernance.Identity.Services;

public static class IdentityServiceCollectionExtensions
{
    /// <summary>Registers the store and services. The host supplies <see cref="IAccessTokenIssuer"/>.</summary>
    public static IServiceCollection AddIdentityStore(this IServiceCollection services, string connectionString, Action<IdentityOptions> configure)
    {
        services.Configure(configure);
        services.AddDbContext<AuthDbContext>(o => o.UseNpgsql(connectionString, AuthDbContext.ConfigureNpgsql));
        Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddSingleton(services, TimeProvider.System);
        services.AddScoped<IdentityService>();
        services.AddScoped<IdentityAdministration>();
        return services;
    }
}
