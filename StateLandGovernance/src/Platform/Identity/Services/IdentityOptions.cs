namespace StateLandGovernance.Identity.Services;

public enum IdentityMode { Legacy, Dual, Standard }

public sealed class IdentityOptions
{
    public const string SectionName = "Identity";

    /// <summary>Legacy (default): /api/identity returns 404 and nothing else changes.</summary>
    public IdentityMode Mode { get; set; } = IdentityMode.Legacy;
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshIdleMinutes { get; set; } = 30;
    public int RefreshAbsoluteHours { get; set; } = 8;
    /// <summary>How long an access token's session check may be cached in-process (0 = always check the database).</summary>
    public int SessionCacheSeconds { get; set; } = 30;
    public string CookieName { get; set; } = "slg_rt";
    /// <summary>Set false only for plain-http local development.</summary>
    public bool CookieSecure { get; set; } = true;
    /// <summary>Exact origins allowed to send credentialed requests. No wildcard is accepted.</summary>
    public string[] AllowedOrigins { get; set; } = ["http://localhost:3000"];
    /// <summary>Phase-2 switch: also emit the land_intelligence_* role next to Applicant/Officer.</summary>
    public bool IssueLandIntelligenceRoles { get; set; }
}
