namespace StateLandGovernance.UnitTests.WorkflowGovernance.Application;

using System.Text.Json;
using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;

/// <summary>The real routing policy, rule file and geography reference file, exactly as the provisioner combines them.</summary>
internal static class RoutingTestData
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static readonly string Root = FindRoot();
    public static string ConfigDirectory => Path.Combine(Root, "docs", "configuration", "user-project-20261016");
    public static string GeographyPath => Path.Combine(Root, "docs", "configuration", "geography", "sri-lanka-admin-divisions.json");
    private static readonly Lazy<RoutingGeography> GeographyData = new(() => GeographyReference.Parse(File.ReadAllText(GeographyPath)));

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "docs", "configuration", "user-project-20261016", "routing-rules.json"))) return dir.FullName;
        throw new FileNotFoundException("docs/configuration/user-project-20261016/routing-rules.json was not found above the test binaries.");
    }

    public static RoutingPolicyDto BasePolicy() =>
        JsonSerializer.Deserialize<RoutingPolicyDto>(File.ReadAllText(Path.Combine(ConfigDirectory, "routing-policy.json")), Web)! with { ApprovedByActorId = Guid.NewGuid() };
    public static RoutingGeography Geography() => GeographyData.Value;
    public static RoutingRuleSet FileRules() => JsonSerializer.Deserialize<RoutingRuleSet>(File.ReadAllText(Path.Combine(ConfigDirectory, "routing-rules.json")), Web)!;
    /// <summary>The rule file with the geography reference data attached, as published.</summary>
    public static RoutingRuleSet Rules() => FileRules() with { Geography = Geography() };
    public static RoutingPolicyDto Merged() => RoutingRuleSetMerger.Apply(BasePolicy(), Rules());
}
