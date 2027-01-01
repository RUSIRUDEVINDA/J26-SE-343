using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MongoDB.Driver;
using StateLandGovernance.Identity.Persistence;

namespace StateLandGovernance.Identity.Services;

public static class IdentityServiceCollectionExtensions
{
    /// <summary>Registers the store and services. The host supplies <see cref="IAccessTokenIssuer"/>.</summary>
    public static IServiceCollection AddIdentityStore(
        this IServiceCollection services,
        string connectionString,
        Action<IdentityOptions> configure,
        IConfiguration? configuration = null)
    {
        services.Configure(configure);
        if (configuration != null)
        {
            services.Configure<EmailSenderOptions>(o =>
                configuration.GetSection(EmailSenderOptions.SectionName).Bind(o));
        }

        var useMongo = IdentityConnection.IsMongoConnectionString(connectionString);
        if (useMongo)
        {
            var (uri, database) = IdentityConnection.ParseMongo(connectionString);
            services.AddSingleton(new MongoClient(uri));
            services.Configure<MongoIdentityOptions>(o => o.DatabaseName = database);
            services.AddHostedService<MongoIdentityIndexInitializer>();
        }

        services.AddDbContext<AuthDbContext>(o => IdentityConnection.ConfigureDbContext(o, connectionString));
        Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddSingleton(services, TimeProvider.System);
        services.AddScoped<IdentityService>();
        services.AddScoped<IdentityAdministration>();
        services.AddScoped<PermissionService>();
        services.AddScoped<IdentityRegistrationService>();
        var useSmtp = string.Equals(
            configuration?[$"{EmailSenderOptions.SectionName}:UseSmtp"],
            "true",
            StringComparison.OrdinalIgnoreCase);
        if (useSmtp)
            services.AddSingleton<IEmailSender, SmtpEmailSender>();
        else
            services.AddSingleton<IEmailSender, LoggingEmailSender>();
        return services;
    }
}
