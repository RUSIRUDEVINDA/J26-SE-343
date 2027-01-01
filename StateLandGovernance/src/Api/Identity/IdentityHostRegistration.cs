using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Authorization;
using StateLandGovernance.Identity.Domain;
using StateLandGovernance.Identity.Persistence;
using StateLandGovernance.Identity.Services;

namespace StateLandGovernance.Api.Identity;

/// <summary>Wires the standard login into the host. In Legacy mode (default) the only effect is that the
/// /api/identity controller is removed from MVC, so those routes are plain 404s and nothing else changes.</summary>
public static class IdentityHostRegistration
{
    public const string CorsPolicy = "IdentityCredentials";

    public static IServiceCollection AddIdentityHost(this IServiceCollection services, IConfiguration configuration)
    {
        var options = new IdentityOptions();
        configuration.GetSection(IdentityOptions.SectionName).Bind(options);
        // always registered so the existing token hook can read the mode
        services.Configure<IdentityOptions>(configuration.GetSection(IdentityOptions.SectionName));
        // named policies used by the WorkflowGovernance controllers (enforced only in Standard)
        services.AddWorkflowGovernancePolicies();
        services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();
        services.AddAuthorizationCore(o =>
            o.AddPolicy(IdentityPolicies.UsersManage, p =>
                p.AddRequirements(new PermissionRequirement(PlatformPermissions.UsersManage, PlatformPermissions.Admin))));

        if (options.Mode == IdentityMode.Legacy)
        {
            services.Configure<MvcOptions>(o => o.Conventions.Add(new RemoveIdentityControllerConvention()));
            return services;
        }

        if (options.Mode == IdentityMode.Standard) StandardModeHardening.EnsureNoBypassFlags(configuration);

        foreach (var origin in options.AllowedOrigins)
            if (origin == "*" || !Uri.TryCreate(origin, UriKind.Absolute, out var uri) || uri.AbsolutePath != "/" || origin.EndsWith('/'))
                throw new InvalidOperationException("Identity:AllowedOrigins must be exact origins such as http://localhost:3000 (no wildcard, no path).");

        var connection = IdentityConnection.ResolveMongoUri(configuration)
            ?? IdentityConnection.ResolvePostgresConnection(configuration)
            ?? Environment.GetEnvironmentVariable("WORKFLOW_GOVERNANCE_CONNECTION")
            ?? throw new InvalidOperationException(
                "Identity:Mode is not Legacy but no connection is configured. Set IDENTITY_MONGODB_URI for MongoDB Atlas, or IDENTITY_CONNECTION for PostgreSQL.");

        services.AddIdentityStore(connection, o => configuration.GetSection(IdentityOptions.SectionName).Bind(o), configuration);
        services.AddSingleton<IAccessTokenIssuer, LandIntelligenceAccessTokenIssuer>();

        // Credentialed CORS only for the exact origins, attached by [EnableCors] on the identity controller only.
        services.Configure<CorsOptions>(c => c.AddPolicy(CorsPolicy, p => p
            .WithOrigins(options.AllowedOrigins)
            .AllowCredentials()
            .WithMethods("GET", "POST", "PUT")
            .WithHeaders("Authorization", "Content-Type", "X-Requested-With", "X-Correlation-ID")
            .WithExposedHeaders("Retry-After", "X-Correlation-ID")));

        // Runs before the existing development hook (registered later in Program.cs), which then skips identity tokens.
        services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, jwt =>
        {
            jwt.Events ??= new JwtBearerEvents();
            var previous = jwt.Events.OnTokenValidated;
            jwt.Events.OnTokenValidated = async context =>
            {
                if (previous != null) await previous(context);
                await ValidateIdentityTokenAsync(context);
            };
        });
        return services;
    }

    private static async Task ValidateIdentityTokenAsync(TokenValidatedContext context)
    {
        var principal = context.Principal;
        var session = principal?.FindFirstValue(LandIntelligenceAccessTokenIssuer.SessionClaim);
        var mode = context.HttpContext.RequestServices.GetRequiredService<IOptions<IdentityOptions>>().Value.Mode;
        if (session == null)
        {
            // Standard accepts only identity tokens; Dual lets the legacy hook decide for everything else.
            if (mode == IdentityMode.Standard) context.Fail("Only standard identity sessions are accepted.");
            return;
        }
        var subject = principal!.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        var baseRoles = principal.FindAll(ClaimTypes.Role).Select(c => c.Value)
            .Where(StateLandGovernance.Identity.Domain.IdentityRoles.All.Contains).Distinct().ToArray();
        // The token must carry identity only: scoped authority claims in a JWT are forgery attempts.
        var forged = principal.Claims.Any(c => c.Type is "capability" or "institution" or "development_account" ||
            c.Type.StartsWith("authority_", StringComparison.Ordinal));
        if (forged || !Guid.TryParse(session, out var family) || !Guid.TryParse(subject, out var user) || baseRoles.Length != 1 ||
            !await context.HttpContext.RequestServices.GetRequiredService<IdentityService>()
                .IsSessionActiveAsync(family, user, baseRoles[0], context.HttpContext.RequestAborted))
            context.Fail("The identity session is revoked, expired or no longer valid.");
    }
}

/// <summary>Removes the identity controller from MVC so /api/identity is a genuine 404 in Legacy mode.</summary>
public sealed class RemoveIdentityControllerConvention : IApplicationModelConvention
{
    public void Apply(ApplicationModel application)
    {
        foreach (var controller in application.Controllers.Where(c => c.ControllerType.AsType() == typeof(IdentityController)).ToList())
            application.Controllers.Remove(controller);
    }
}
