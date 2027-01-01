using Microsoft.Extensions.Options;
using StateLandGovernance.Identity.Services;

namespace StateLandGovernance.Api.Identity;

/// <summary>
/// Identity:Mode = Standard only. Dual and Legacy never register any of this.
/// 1) startup refuses to run while Development-only bypass settings are on;
/// 2) spoofable actor headers are removed before authentication so the dev header principal can never form;
/// 3) the development sign-in routes and the C1 demo-session mint answer 401 with no body.
/// (Legacy and demo tokens are rejected by the identity token hook; see IdentityHostRegistration.)
/// </summary>
public static class StandardModeHardening
{
    /// <summary>Configuration switches that open a login or identity bypass. Any of them true blocks Standard startup.</summary>
    public static readonly string[] BypassFlags =
    [
        "LocalDevelopmentSignIn:Enabled",
        "PortalAuthentication:Enabled",
        "LandIntelligence:Authentication:AllowDemoOwnerHeader",
        "LandIntelligence:Authentication:AllowDevelopmentSessionEndpoint",
    ];

    /// <summary>Request headers that can assert an identity without a token.</summary>
    public static readonly string[] SpoofableHeaders = ["X-Actor-Role", "X-Actor-Id", "X-Lease-File-Workspace-Actor"];

    /// <summary>Route prefixes of the development sign-in surface and the C1 demo-session mint.</summary>
    public static readonly string[] BlockedPrefixes = ["/api/auth", "/api/development-auth", "/api/v1/land/auth/session"];

    /// <summary>
    /// Routes that have no authorization of their own (see AUTHZ_GAP.md) and must not be reachable anonymously in Standard.
    /// POST /api/workflow-governance/ocr/demo sends uploaded documents to OCR and the external extraction service.
    /// </summary>
    public static readonly string[] AuthenticatedOnlyPrefixes = ["/api/workflow-governance/ocr"];

    public static void EnsureNoBypassFlags(IConfiguration configuration)
    {
        var enabled = BypassFlags.Where(k => configuration.GetValue<bool>(k)).ToArray();
        if (enabled.Length == 0) return;
        throw new InvalidOperationException(
            "Identity:Mode=Standard cannot start while Development-only bypass settings are enabled: " +
            string.Join(", ", enabled) + ". Set each to false (or remove it) and start again. " +
            "To keep the old development login use Identity:Mode=Dual or Legacy.");
    }

    /// <summary>Adds the Standard middleware only when the configured mode is Standard.</summary>
    public static IApplicationBuilder UseStandardIdentityHardening(this IApplicationBuilder app)
    {
        if (app.ApplicationServices.GetRequiredService<IOptions<IdentityOptions>>().Value.Mode != IdentityMode.Standard) return app;
        return app.Use(async (context, next) =>
        {
            foreach (var header in SpoofableHeaders) context.Request.Headers.Remove(header);
            var path = context.Request.Path;
            if (BlockedPrefixes.Any(p => path.StartsWithSegments(p, StringComparison.OrdinalIgnoreCase)))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized; // deliberately empty body
                return;
            }
            await next();
        });
    }

    /// <summary>
    /// Must run after UseAuthentication. In Standard, the unguarded OCR demo routes require a signed-in user (401 otherwise).
    /// If OcrDemo:Enabled is on, a warning is logged at startup: the endpoint then exists and is open to ANY authenticated role.
    /// </summary>
    public static IApplicationBuilder UseStandardIdentityAuthenticationGuards(this IApplicationBuilder app)
    {
        if (app.ApplicationServices.GetRequiredService<IOptions<IdentityOptions>>().Value.Mode != IdentityMode.Standard) return app;
        var configuration = app.ApplicationServices.GetRequiredService<IConfiguration>();
        if (configuration.GetValue<bool>("WorkflowGovernance:OcrDemo:Enabled"))
            app.ApplicationServices.GetRequiredService<ILoggerFactory>().CreateLogger("StandardModeHardening").LogWarning(
                "WorkflowGovernance:OcrDemo:Enabled is true in Identity:Mode=Standard. The OCR demo endpoint now requires a signed-in user, but any authenticated role can use it.");
        return app.Use(async (context, next) =>
        {
            if (context.User.Identity?.IsAuthenticated != true &&
                AuthenticatedOnlyPrefixes.Any(p => context.Request.Path.StartsWithSegments(p, StringComparison.OrdinalIgnoreCase)))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }
            await next();
        });
    }
}
