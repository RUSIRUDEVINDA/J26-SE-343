namespace StateLandGovernance.Identity.Domain;

/// <summary>Stable permission keys granted by the commissioner (or sign-up defaults).</summary>
public static class PlatformPermissions
{
    public const string Admin = "platform.admin";
    public const string UsersManage = "users.manage";
    public const string UsersView = "users.view";

    public const string LandIntelligenceApplicant = "land_intelligence.applicant";
    public const string LandIntelligenceOfficerVerify = "land_intelligence.officer.verify";
    public const string LandIntelligenceOfficerValuation = "land_intelligence.officer.valuation";
    public const string LandIntelligenceOfficerLookup = "land_intelligence.officer.lookup";
    public const string LandIntelligenceAuthorityDecide = "land_intelligence.authority.decide";

    public static readonly IReadOnlyList<string> ApplicantSignUpDefaults = [LandIntelligenceApplicant];

    public static readonly IReadOnlyList<string> CommissionerBootstrap =
    [
        Admin,
        UsersManage,
        UsersView,
        LandIntelligenceApplicant,
        LandIntelligenceOfficerVerify,
        LandIntelligenceOfficerValuation,
        LandIntelligenceOfficerLookup,
        LandIntelligenceAuthorityDecide,
    ];

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        Admin, UsersManage, UsersView,
        LandIntelligenceApplicant,
        LandIntelligenceOfficerVerify,
        LandIntelligenceOfficerValuation,
        LandIntelligenceOfficerLookup,
        LandIntelligenceAuthorityDecide,
    };

    public static bool IsValid(string? permission) =>
        !string.IsNullOrWhiteSpace(permission) && All.Contains(permission.Trim());

    public static bool ImpliesAll(string permission) => permission == Admin;
}