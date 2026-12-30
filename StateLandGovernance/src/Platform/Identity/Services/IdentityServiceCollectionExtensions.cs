using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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
        services.AddDbContext<AuthDbContext>(o => o.UseNpgsql(connectionString, AuthDbContext.ConfigureNpgsql));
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
