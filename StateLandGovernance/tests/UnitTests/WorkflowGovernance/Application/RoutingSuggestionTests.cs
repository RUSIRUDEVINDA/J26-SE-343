namespace StateLandGovernance.UnitTests.WorkflowGovernance.Application;

using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;
using StateLandGovernance.WorkflowGovernance.Presentation.Controllers;

/// <summary>Suggestions: institutions the reviewed rules offer to the DS but never add. Uses the real rule file merged into policy 3.0.</summary>
public sealed class RoutingSuggestionTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static readonly string ConfigDirectory = FindConfigDirectory();

    private static string FindConfigDirectory()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "docs", "configuration", "user-project-20261016");
            if (File.Exists(Path.Combine(candidate, "routing-rules.json"))) return candidate;
        }
        throw new FileNotFoundException("routing-rules.json was not found above the test binaries.");
    }

    private static RoutingPolicyDto BasePolicy() => RoutingTestData.BasePolicy();
    private static RoutingRuleSet Rules() => RoutingTestData.Rules();
    private static RoutingPolicyDto Merged() => RoutingTestData.Merged();

    private static Dictionary<string, string> Case(string district = "Kurunegala", string ds = "Polgahawela", string? use = "Tourism",
        string applicant = "Individual", string extent = "10")
    {
        var facts = new Dictionary<string, string>
        {
            ["district"] = district, ["divisional_secretariat_division"] = ds, ["land_location"] = "Town",
            ["applicant_type"] = applicant, ["land_extent"] = extent, ["land_extent_unit"] = "acres",
        };
        if (use is not null) facts["proposed_land_use"] = use;
        return facts;
    }

    private static IReadOnlyList<PlanSuggestion> Suggest(Dictionary<string, string> facts, params string[] participating) =>
        WorkflowPlanningService.BuildSuggestions(Merged(), facts, participating);
    private static IEnumerable<string> Codes(IEnumerable<PlanSuggestion> suggestions) => suggestions.Select(s => s.Institution);

    [Fact]
    public void Tourism_SuggestsCoastArchaeologyUdaAndBoi_WithAPlainReasonAndTheRuleId()
    {
        var suggestions = Suggest(Case(use: "Tourism hotel"));
        foreach (var code in new[] { "COAST_CONSERVATION_DEPARTMENT", "DEPARTMENT_OF_ARCHAEOLOGY", "URBAN_DEVELOPMENT_AUTHORITY", "BOARD_OF_INVESTMENT" })
            Assert.Contains(code, Codes(suggestions));
        var coast = suggestions.Single(s => s.Institution == "COAST_CONSERVATION_DEPARTMENT");
        Assert.Equal(["SUG-TOURISM-COAST"], coast.RuleIds);
        Assert.Contains("Coast Conservation", coast.Reason);
        // Tourism's own institutions are added by rules, so they are not also suggested.
        Assert.DoesNotContain("TOURISM_DEVELOPMENT_AUTHORITY", Codes(suggestions));
        Assert.DoesNotContain("CENTRAL_ENVIRONMENTAL_AUTHORITY", Codes(suggestions));
    }

    [Fact]
    public void Agriculture_SuggestsIrrigation_AndDoesNotAddIt()
    {
        var facts = Case(use: "Agricultural cultivation");
        Assert.Contains("IRRIGATION_DEPARTMENT", Codes(Suggest(facts)));
        var stages = ProjectWorkflowGraph.Build(Merged(), "TEST", facts);
        Assert.DoesNotContain(stages, s => s.InstitutionCode.Value == "IRRIGATION_DEPARTMENT");
    }

    [Fact]
    public void WhenTheLandUseIsMissing_NothingIsSuggestedFromIt_AndNothingBlocks()
    {
        var facts = Case(use: null);
        Assert.Empty(Suggest(facts));
        Assert.NotEmpty(ProjectWorkflowGraph.Build(Merged(), "TEST", facts));
        var skipped = RoutingRuleEngine.Evaluate(Rules(), facts).Skipped;
        Assert.Contains(skipped, s => s.RuleId == "SUG-FOREST" && !s.Inactive && s.Reason.Contains("land_use"));
    }

    [Fact]
    public void Housing_OffersUdaAndNhda_ButAddsOnlyTheLocalAuthority()
    {
        var facts = Case(use: "Housing scheme");
        var codes = Codes(Suggest(facts)).ToList();
        Assert.Contains("URBAN_DEVELOPMENT_AUTHORITY", codes);
        Assert.Contains("NATIONAL_HOUSING_DEVELOPMENT_AUTHORITY", codes);
        var stages = ProjectWorkflowGraph.Build(Merged(), "TEST", facts);
        Assert.Contains(stages, s => s.InstitutionCode.Value == "LOCAL_AUTHORITY");
        Assert.DoesNotContain(stages, s => s.InstitutionCode.Value is "URBAN_DEVELOPMENT_AUTHORITY" or "NATIONAL_HOUSING_DEVELOPMENT_AUTHORITY");
        Assert.Contains("Choose the UDA or the NHDA", Suggest(facts).Single(s => s.Institution == "URBAN_DEVELOPMENT_AUTHORITY").Reason);
    }

    [Fact]
    public void CommercialAndTourism_SuggestBoi_ButAHousingCaseDoesNot()
    {
        Assert.Contains("BOARD_OF_INVESTMENT", Codes(Suggest(Case(use: "Industrial park"))));
        Assert.Contains("BOARD_OF_INVESTMENT", Codes(Suggest(Case(use: "Tourism"))));
        Assert.DoesNotContain("BOARD_OF_INVESTMENT", Codes(Suggest(Case(use: "Housing scheme"))));
    }

    [Fact]
    public void ACompanyApplicant_AddsABoiReasonToTheSameSuggestion()
    {
        var suggestion = Suggest(Case(use: "Industrial park", applicant: "Private Limited Company")).Single(s => s.Institution == "BOARD_OF_INVESTMENT");
        Assert.Contains("SUG-BOI-INVESTMENT", suggestion.RuleIds);
        Assert.Contains("SUG-COMPANY-BOI", suggestion.RuleIds);
    }

    [Fact]
    public void Mahaweli_IsOnlySuggestedInTheListedDistricts()
    {
        Assert.Contains("MAHAWELI_AUTHORITY", Codes(Suggest(Case(district: "Anuradhapura", ds: "Unlisted DS"))));
        Assert.DoesNotContain("MAHAWELI_AUTHORITY", Codes(Suggest(Case(district: "Galle", ds: "Unlisted DS"))));
    }

    [Fact]
    public void GeneralSuggestions_AppearForAnyKnownLandUse_OnlyWhenTheDistrictRuleFitsOrNone()
    {
        var codes = Codes(Suggest(Case(use: "Tea estate"))).ToList();
        foreach (var code in new[] { "FOREST_DEPARTMENT", "WILDLIFE_CONSERVATION_DEPARTMENT", "ROAD_DEVELOPMENT_AUTHORITY", "SRI_LANKA_RAILWAYS", "CENTRAL_ENVIRONMENTAL_AUTHORITY" })
            Assert.Contains(code, codes);
        Assert.DoesNotContain("NATIONAL_BUILDING_RESEARCH_ORGANISATION", codes);                 // Kurunegala is not on the landslide list
        Assert.Contains("NATIONAL_BUILDING_RESEARCH_ORGANISATION", Codes(Suggest(Case(district: "Kandy", ds: "Unlisted DS", use: "Tea estate"))));
    }

    [Fact]
    public void AnInstitutionAlreadyOnThePlan_IsNeverSuggested()
    {
        var facts = Case(use: "Tourism");
        Assert.Contains("COAST_CONSERVATION_DEPARTMENT", Codes(Suggest(facts)));
        Assert.DoesNotContain("COAST_CONSERVATION_DEPARTMENT", Codes(Suggest(facts, "COAST_CONSERVATION_DEPARTMENT")));
        Assert.DoesNotContain("coast_conservation_department", Codes(Suggest(facts, "COAST_CONSERVATION_DEPARTMENT")));
    }

    [Fact]
    public void SuggestionsNeverBlockGeneration_EvenWhenTheAreaCheckFails()
    {
        // A DS division in another district blocks the PLAN with a clear message; the suggestion list just stays empty.
        var mismatch = Case(district: "Kurunegala", ds: "Chilaw", use: "Tourism");
        Assert.Throws<InvalidOperationException>(() => ProjectWorkflowGraph.Build(Merged(), "TEST", mismatch));
        Assert.Empty(Suggest(mismatch));
    }

    [Fact]
    public void ThePlanAndItsFingerprintInputs_AreTheSameWhetherOrNotSuggestionsAreComputed()
    {
        var policy = Merged();
        var facts = Case(use: "Tourism");
        var options = CaseScreeningService.JsonOptions;
        var before = JsonSerializer.Serialize(new { policy }, options);
        var stagesBefore = ProjectWorkflowGraph.Build(policy, "TEST", facts).Select(s => (s.StageCode.Value, s.InstitutionCode.Value, s.ReasonDescription)).ToList();

        Assert.NotEmpty(WorkflowPlanningService.BuildSuggestions(policy, facts, []));

        Assert.Equal(before, JsonSerializer.Serialize(new { policy }, options));
        Assert.Equal(stagesBefore, ProjectWorkflowGraph.Build(policy, "TEST", facts).Select(s => (s.StageCode.Value, s.InstitutionCode.Value, s.ReasonDescription)).ToList());
        // The planner binding is a hash of the serialized policy and case evidence. It has no suggestion field.
        Assert.DoesNotContain("suggest", WorkflowPlanningService.Fingerprint(before), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(WorkflowPlanningService.Fingerprint(before), WorkflowPlanningService.Fingerprint(JsonSerializer.Serialize(new { policy }, options)));
    }

    [Fact]
    public void EverySuggestedInstitution_IsInThePolicyPool_SoTheExistingAddActionAcceptsIt()
    {
        var policy = Merged();
        var suggested = Rules().Rules.Where(r => r.Mode == "suggest").SelectMany(r => r.Add).Distinct().ToList();
        Assert.NotEmpty(suggested);
        foreach (var code in suggested)
        {
            Assert.Contains(code, policy.Institutions);                       // AddDepartmentAsync requires this
            Assert.False(ProjectWorkflowGraph.IsReservedStage(code), code);   // never a mandatory or final stage
        }
    }

    [Fact]
    public void TheSuggestionsEndpoint_IsADsOnlyReadOnlyInstitutionRoute()
    {
        var method = typeof(CasesController).GetMethod("ExecutionSuggestions", BindingFlags.Public | BindingFlags.Instance)!;
        Assert.Equal("{caseId:guid}/workflow-execution/suggestions", method.GetCustomAttribute<HttpGetAttribute>()!.Template);
        Assert.Equal("WorkflowGovernance.Institution", method.GetCustomAttribute<AuthorizeAttribute>()!.Policy);
        Assert.Null(method.GetCustomAttribute<HttpPostAttribute>());
    }

    // ---- the file and the merger ----

    [Fact]
    public void ModeSurvivesTheDatabaseJsonRoundTrip()
    {
        var options = CaseScreeningService.JsonOptions;
        var loaded = JsonSerializer.Deserialize<RoutingPolicyDto>(JsonSerializer.Serialize(Merged(), options), options)!;
        Assert.Equal(Rules().Rules.Count(r => r.Mode == "suggest"), loaded.ProjectRouting!.RuleSet!.Rules.Count(r => r.Mode == "suggest"));
        Assert.NotEmpty(WorkflowPlanningService.BuildSuggestions(loaded, Case(use: "Tourism"), []));
    }

    [Fact]
    public void TheRuleFile_SaysWhichRulesSuggestAndWhichAdd()
    {
        var rules = Rules().Rules;
        Assert.All(rules, r => Assert.Contains(r.Mode, new[] { "auto", "suggest" }));
        Assert.All(rules.Where(r => r.Mode == "suggest"), r => Assert.True(r.Replaces is null or { Count: 0 } && r.AddEvidence is null or { Count: 0 }, r.Id));
        // Suggestion rules only depend on facts the system has.
        var available = new[] { "land_use", "applicant_category", "extent_acres", "district", "divisional_secretariat_division", "land_location" };
        foreach (var rule in rules.Where(r => r.Active)) Assert.All(rule.When.Keys, k => Assert.Contains(k, available));
        Assert.Equal(["FLAG-INTER-PROVINCIAL", "SUG-INSTITUTIONAL-MINISTRY"], rules.Where(r => !r.Active).Select(r => r.Id).Order().ToList());
    }

    [Fact]
    public void TheMerger_RejectsABadSuggestionRule()
    {
        var rules = Rules();
        var good = rules.Rules.First(r => r.Id == "SUG-TOURISM-COAST");
        RoutingPolicyDto Apply(RoutingRule rule) => RoutingRuleSetMerger.Apply(BasePolicy(), rules with { Rules = [rule] });
        Assert.NotNull(Apply(good));
        Assert.Throws<ArgumentException>(() => Apply(good with { Mode = "maybe" }));
        Assert.Throws<ArgumentException>(() => Apply(good with { Add = ["MINISTER_OF_LANDS"] }));
        Assert.Throws<ArgumentException>(() => Apply(good with { Add = ["CABINET_OF_MINISTERS"] }));
        Assert.Throws<ArgumentException>(() => Apply(good with { Replaces = ["PROVINCIAL_LC"] }));
        Assert.Throws<ArgumentException>(() => Apply(good with { AddEvidence = ["Something"] }));
        Assert.Throws<ArgumentException>(() => Apply(good with { Add = [] }));
        Assert.NotNull(Apply(good with { Add = [], Active = false, InactiveReason = "No institution codes yet." }));
    }

    [Fact]
    public void ASuggestionRuleNeverChangesWhichInstitutionsTheAutomaticRulesAdd()
    {
        var facts = Case(use: "Tourism");
        var withSuggestions = RoutingRuleEngine.Evaluate(Rules(), facts);
        var withoutSuggestions = RoutingRuleEngine.Evaluate(Rules() with { Rules = Rules().Rules.Where(r => r.Mode != "suggest").ToList() }, facts);
        Assert.Equal(withoutSuggestions.Added.Keys.Order().ToList(), withSuggestions.Added.Keys.Order().ToList());
        Assert.Equal(withoutSuggestions.MatchedRuleIds, withSuggestions.MatchedRuleIds);
    }
}
