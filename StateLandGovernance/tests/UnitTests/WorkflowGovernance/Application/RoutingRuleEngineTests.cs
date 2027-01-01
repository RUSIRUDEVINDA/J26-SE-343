namespace StateLandGovernance.UnitTests.WorkflowGovernance.Application;

using System.Text.Json;
using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;
using StateLandGovernance.WorkflowGovernance.Domain.WorkflowPlanning;

/// <summary>
/// Runs the real reviewed rule file (docs/configuration/user-project-20261016/routing-rules.json) merged into the real
/// routing policy 3.0, so these tests describe what the provisioner will publish. Facts are synthetic test inputs.
/// </summary>
public sealed class RoutingRuleEngineTests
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
        throw new FileNotFoundException("docs/configuration/user-project-20261016/routing-rules.json was not found above the test binaries.");
    }

    private static RoutingPolicyDto BasePolicy() => RoutingTestData.BasePolicy();
    private static RoutingRuleSet Rules() => RoutingTestData.Rules();
    private static RoutingPolicyDto Merged() => RoutingTestData.Merged();

    private static Dictionary<string, string> Case(string district = "Kurunegala", string ds = "Polgahawela", string location = "Nikaweratiya town",
        string use = "Tourism", string? extent = "10", string unit = "acres", string applicant = "Individual")
    {
        var facts = new Dictionary<string, string>
        {
            ["district"] = district, ["divisional_secretariat_division"] = ds, ["land_location"] = location,
            ["proposed_land_use"] = use, ["applicant_type"] = applicant,
        };
        if (extent is not null) { facts["land_extent"] = extent; facts["land_extent_unit"] = unit; }
        return facts;
    }

    private static IReadOnlyList<WorkflowStage> Build(Dictionary<string, string> facts, RoutingPolicyDto? policy = null) =>
        ProjectWorkflowGraph.Build(policy ?? Merged(), "TEST", facts);
    private static IEnumerable<string> Externals(IReadOnlyList<WorkflowStage> stages) =>
        stages.Where(s => s.StageCode.Value.StartsWith("EXTERNAL_")).Select(s => s.InstitutionCode.Value);
    private static string Why(IReadOnlyList<WorkflowStage> stages, string institution) =>
        stages.Single(s => s.InstitutionCode.Value == institution).ReasonDescription;

    // ---- the cases the owner listed ----

    [Fact]
    public void Tourism_AddsSltdaAndCea_AndNamesTheRulesThatCausedThem()
    {
        var stages = Build(Case(use: "Tourism hotel and resort"));
        var externals = Externals(stages).ToList();
        Assert.Contains("TOURISM_DEVELOPMENT_AUTHORITY", externals);
        Assert.Contains("CENTRAL_ENVIRONMENTAL_AUTHORITY", externals);
        Assert.Contains("DEPARTMENT_OF_AGRICULTURE", externals);            // base chain, every case
        Assert.DoesNotContain("AGRARIAN_DEVELOPMENT_DEPARTMENT", externals);
        Assert.Contains("LU-TOURISM", Why(stages, "TOURISM_DEVELOPMENT_AUTHORITY"));
        Assert.Contains("LU-TOURISM", Why(stages, "CENTRAL_ENVIRONMENTAL_AUTHORITY"));
        Assert.Contains("BASE-AGRICULTURE", Why(stages, "DEPARTMENT_OF_AGRICULTURE"));
    }

    [Fact]
    public void Agriculture_AddsAgrarianDevelopment_ButNotIrrigationWithoutTheWaterFlag()
    {
        var stages = Build(Case(use: "Agricultural cultivation"));
        var externals = Externals(stages).ToList();
        Assert.Contains("AGRARIAN_DEVELOPMENT_DEPARTMENT", externals);
        Assert.Contains("DEPARTMENT_OF_AGRICULTURE", externals);
        Assert.DoesNotContain("IRRIGATION_DEPARTMENT", externals);
        Assert.Contains("LU-AGRICULTURE-AGRARIAN", Why(stages, "AGRARIAN_DEVELOPMENT_DEPARTMENT"));
    }

    [Fact]
    public void OverFiftyAcres_EndsWithCabinet_AndHasNoMinisterStage()
    {
        var stages = Build(Case(extent: "50.000001"));
        Assert.Equal("CABINET", stages.Single(s => s.IsFinalDecision).StageCode.Value);
        Assert.DoesNotContain(stages, s => s.StageCode.Value == "MINISTER");
        Assert.Contains("EXTENT-GT-50", Why(stages, "CABINET_OF_MINISTERS"));
        var ministry = stages.Single(s => s.StageCode.Value == "MINISTRY");
        Assert.Contains(ministry.Id, stages.Single(s => s.StageCode.Value == "CABINET").Prerequisites);
    }

    [Theory]
    [InlineData("50", "acres")]
    [InlineData("20.234282112", "ha")]
    [InlineData("200", "roods")]
    [InlineData("8000", "perches")]
    [InlineData("49.999999", "acres")]
    public void ExactlyFiftyAcres_OrLess_EndsWithTheMinister_AndHasNoCabinet(string extent, string unit)
    {
        var stages = Build(Case(extent: extent, unit: unit));
        Assert.Equal("MINISTER", stages.Single(s => s.IsFinalDecision).StageCode.Value);
        Assert.DoesNotContain(stages, s => s.StageCode.Value == "CABINET");
        Assert.Contains("EXTENT-LE-50", Why(stages, "MINISTER_OF_LANDS"));
    }

    [Fact]
    public void ExtentJustOverFiftyAcres_InHectares_GoesToCabinet()
    {
        Assert.Equal("CABINET", Build(Case(extent: "20.234282113", unit: "ha")).Single(s => s.IsFinalDecision).StageCode.Value);
    }

    [Fact]
    public void ADistrictThatPreviouslyHadNoRules_NowGetsItsInstitutions()
    {
        // Routing policy 3.0 on its own: outside Puttalam only the old land-use table applied, so a tourism case got one agency.
        var before = Externals(Build(Case(use: "Tourism"), BasePolicy())).ToList();
        Assert.Equal(["TOURISM_DEVELOPMENT_AUTHORITY"], before);

        var after = Externals(Build(Case(use: "Tourism"))).ToList();
        Assert.Contains("TOURISM_DEVELOPMENT_AUTHORITY", after);
        Assert.Contains("CENTRAL_ENVIRONMENTAL_AUTHORITY", after);
        Assert.Contains("DEPARTMENT_OF_AGRICULTURE", after);
        Assert.True(after.Count > before.Count);
    }

    [Fact]
    public void AnyDistrictIsRoutable_AndNoLocationAgencyIsInventedOutsidePuttalam()
    {
        foreach (var district in new[] { "Kurunegala", "Colombo", "Hambantota", "Jaffna", "Kandy" })
        {
            var stages = Build(Case(district: district, ds: "Unlisted DS", use: "Residential"));
            Assert.Equal("PROVINCIAL_LC", stages.Single(s => s.StageCode.Value.EndsWith("_LC")).StageCode.Value);
            Assert.DoesNotContain("COAST_CONSERVATION_DEPARTMENT", Externals(stages));
            Assert.DoesNotContain(stages, s => s.ReasonDescription.Contains("PUTTALAM-"));
        }
    }

    [Fact]
    public void PuttalamLocationRules_StillApply_AsRules()
    {
        var stages = Build(Case(district: "Puttalam", ds: "Kalpitiya", location: "Kalpitiya lagoon side", use: "Tourism"));
        Assert.Contains("COAST_CONSERVATION_DEPARTMENT", Externals(stages));
        Assert.Contains("PUTTALAM-LOCATION-KALPITIYA", Why(stages, "COAST_CONSERVATION_DEPARTMENT"));
    }

    [Fact]
    public void AnInactiveRule_IsKeptButSkipped_AndNeverBlocks()
    {
        var facts = Case(use: "Institutional");
        var evaluation = RoutingRuleEngine.Evaluate(Rules(), facts);

        var skipped = evaluation.Skipped.Single(s => s.RuleId == "SUG-INSTITUTIONAL-MINISTRY");
        Assert.True(skipped.Inactive);
        Assert.Contains("depends on the purpose", skipped.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(Build(facts));                 // generation still succeeds
    }

    [Fact]
    public void EveryInactiveRuleInTheFile_SaysWhy_AndIsNeverApplied()
    {
        var rules = Rules();
        var inactive = rules.Rules.Where(r => !r.Active).ToList();
        Assert.NotEmpty(inactive);
        Assert.All(inactive, r => Assert.False(string.IsNullOrWhiteSpace(r.InactiveReason), r.Id));
        // A case that would trip every location flag and the investor flags changes nothing.
        var facts = Case(use: "Agricultural cultivation");
        foreach (var rule in inactive.SelectMany(r => r.When.Keys).Where(k => k.StartsWith("flag.")).Distinct()) facts[rule] = "true";
        var evaluation = RoutingRuleEngine.Evaluate(rules, facts);
        Assert.DoesNotContain(evaluation.MatchedRuleIds, id => inactive.Any(r => r.Id == id));
    }

    [Fact]
    public void AnActiveRuleWhoseInputIsMissing_IsSkippedNotBlocked()
    {
        var evaluation = RoutingRuleEngine.Evaluate(Rules(), Case(extent: null));
        Assert.Contains(evaluation.Skipped, s => s.RuleId == "EXTENT-LE-50" && !s.Inactive && s.Reason.Contains("extent_acres"));
        Assert.Contains(evaluation.Skipped, s => s.RuleId == "EXTENT-GT-50" && !s.Inactive);

        var stages = Build(Case(extent: null));
        // The standing Minister approval stays, no Cabinet stage is invented, and the plan says why.
        Assert.Equal("MINISTER", stages.Single(s => s.IsFinalDecision).StageCode.Value);
        Assert.DoesNotContain(stages, s => s.StageCode.Value == "CABINET");
        Assert.Contains("could not be read", Why(stages, "MINISTER_OF_LANDS"));
    }

    [Fact]
    public void AnExtentWithNoUnit_IsNotGuessed()
    {
        var facts = Case(extent: "75", unit: "");
        facts.Remove("land_extent_unit");
        Assert.Null(RoutingRuleEngine.Evaluate(Rules(), facts).ExtentAcres);
        Assert.Equal("MINISTER", Build(facts).Single(s => s.IsFinalDecision).StageCode.Value);
    }

    // ---- the one thing that blocks: DS, district and province must agree ----

    [Fact]
    public void ADsDivisionInAnotherDistrict_IsBlockedWithAClearMessage()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Build(Case(district: "Kurunegala", ds: "Chilaw")));
        Assert.Contains("'Chilaw'", ex.Message);
        Assert.Contains("belongs to Puttalam district", ex.Message);
        Assert.Contains("'Kurunegala'", ex.Message);
        Assert.Contains("Correct the district or the Divisional Secretariat division", ex.Message);
    }

    [Theory]
    [InlineData("Puttalam", "Chilaw")]
    [InlineData("Puttalam District", "Chilaw DS Division")]
    [InlineData("පුත්තලම", "Chilaw")]
    public void ADsDivisionAndDistrictThatAgree_AreAccepted(string district, string ds) =>
        Assert.NotEmpty(Build(Case(district: district, ds: ds)));

    [Fact]
    public void ADsDivisionTheFileDoesNotKnow_IsNotChecked_AndDoesNotBlock() =>
        Assert.NotEmpty(Build(Case(district: "Colombo", ds: "Thimbirigasyaya")));

    [Fact]
    public void AProvinceThatDisagreesWithTheDistrict_IsBlocked()
    {
        var facts = Case(district: "Kurunegala");
        facts["province"] = "Southern";
        var ex = Assert.Throws<InvalidOperationException>(() => Build(facts));
        Assert.Contains("North-Western", ex.Message);
        facts["province"] = "North Western Province";
        Assert.NotEmpty(Build(facts));
    }

    [Fact]
    public void TheMismatchSurfacesThroughTheSamePathThePlannerUsesForItsBlockers()
    {
        // WorkflowPlanningService catches InvalidOperationException from the graph and reports its message as a blocker.
        Assert.IsType<InvalidOperationException>(Record.Exception(() => Build(Case(district: "Galle", ds: "Anamaduwa"))));
    }

    // ---- additive rules, evidence and plan output ----

    [Fact]
    public void SeveralRulesForOneInstitution_GiveOneStageThatNamesEveryRule()
    {
        var stages = Build(Case(use: "Quarry and industrial park"));
        Assert.Single(stages, s => s.InstitutionCode.Value == "CENTRAL_ENVIRONMENTAL_AUTHORITY");
        var why = Why(stages, "CENTRAL_ENVIRONMENTAL_AUTHORITY");
        Assert.Contains("LU-MINING", why);
        Assert.Contains("LU-COMMERCIAL-INDUSTRIAL", why);
        Assert.Contains(stages, s => s.InstitutionCode.Value == "GEOLOGICAL_SURVEY_AND_MINES_BUREAU");
    }

    [Theory]
    [InlineData("Fish farm and prawn hatchery", "FISHERIES_DEPARTMENT", "NATIONAL_AQUACULTURE_DEVELOPMENT_AUTHORITY")]
    [InlineData("Solar power plant", "SUSTAINABLE_ENERGY_AUTHORITY", "CEYLON_ELECTRICITY_BOARD")]
    [InlineData("Tea estate", "STATE_PLANTATION_BODIES", null)]
    [InlineData("Warehouse and logistics hub", "SRI_LANKA_PORTS_AUTHORITY", null)]
    [InlineData("Housing scheme", "LOCAL_AUTHORITY", null)]   // the UDA or NHDA is a DS suggestion, see RoutingSuggestionTests
    public void EachLandUseGroup_AddsItsInstitutions(string use, string first, string? second)
    {
        var externals = Externals(Build(Case(use: use))).ToList();
        Assert.Contains(first, externals);
        if (second is not null) Assert.Contains(second, externals);
    }

    // Rules file 1.2: everyday English and Sinhala wording reaches the same land-use group. Each row is a land use an officer
    // could really have verified, and the institution is one that the group adds automatically.
    [Theory]
    [InlineData("Holiday villas and homestay", "TOURISM_DEVELOPMENT_AUTHORITY")]
    [InlineData("Tourist hotel project", "TOURISM_DEVELOPMENT_AUTHORITY")]
    [InlineData("සංචාරක හෝටලය", "TOURISM_DEVELOPMENT_AUTHORITY")]
    [InlineData("නවාතැන්පොළ ව්\u200dයාපෘතිය", "TOURISM_DEVELOPMENT_AUTHORITY")]
    [InlineData("Farmland for vegetable crops", "AGRARIAN_DEVELOPMENT_DEPARTMENT")]
    [InlineData("ගොවිපල", "AGRARIAN_DEVELOPMENT_DEPARTMENT")]
    [InlineData("ගොවිපළ සහ ගොවිතැන", "AGRARIAN_DEVELOPMENT_DEPARTMENT")]
    [InlineData("කෘෂිකාර්මික ව්\u200dයාපෘතිය", "AGRARIAN_DEVELOPMENT_DEPARTMENT")]
    [InlineData("Dairy and poultry farm", "AGRARIAN_DEVELOPMENT_DEPARTMENT")]
    [InlineData("සත්ව පාලන ව්\u200dයාපෘතිය", "AGRARIAN_DEVELOPMENT_DEPARTMENT")]
    [InlineData("Shop and office building", "CENTRAL_ENVIRONMENTAL_AUTHORITY")]
    [InlineData("වාණිජ ගොඩනැගිල්ල", "CENTRAL_ENVIRONMENTAL_AUTHORITY")]
    [InlineData("Garment factory", "CENTRAL_ENVIRONMENTAL_AUTHORITY")]
    [InlineData("කර්මාන්ත ශාලාව", "CENTRAL_ENVIRONMENTAL_AUTHORITY")]
    [InlineData("Staff residence", "LOCAL_AUTHORITY")]
    [InlineData("නිවාස ව්\u200dයාපෘතිය", "LOCAL_AUTHORITY")]
    [InlineData("ධීවර ව්\u200dයාපෘතිය", "FISHERIES_DEPARTMENT")]
    [InlineData("ඛනිජ කැණීම", "GEOLOGICAL_SURVEY_AND_MINES_BUREAU")]
    [InlineData("සූර්ය බලාගාරය", "SUSTAINABLE_ENERGY_AUTHORITY")]
    [InlineData("ආගමික ස්ථානය", "LOCAL_AUTHORITY")]
    [InlineData("ගබඩා සංකීර්ණය", "SRI_LANKA_PORTS_AUTHORITY")]
    [InlineData("සංරක්ෂණ ව්\u200dයාපෘතිය", "FOREST_DEPARTMENT")]
    public void EverydayEnglishAndSinhalaLandUseWording_ReachesTheSameRules(string use, string institution) =>
        Assert.Contains(institution, Externals(Build(Case(use: use))));

    // Words that would be too broad were left out on purpose: "farm" alone is also a wind or fish farm, "villa" is inside
    // "village", and "house" is inside "guest house". Each of these must NOT pick up the wrong group.
    [Theory]
    [InlineData("Wind farm", "AGRARIAN_DEVELOPMENT_DEPARTMENT")]
    [InlineData("Solar farm", "AGRARIAN_DEVELOPMENT_DEPARTMENT")]
    [InlineData("Village community hall", "TOURISM_DEVELOPMENT_AUTHORITY")]
    [InlineData("Government office", "TOURISM_DEVELOPMENT_AUTHORITY")]
    public void TooBroadWordsDoNotPullInTheWrongInstitution(string use, string institution) =>
        Assert.DoesNotContain(institution, Externals(Build(Case(use: use))));

    // ---- D6: flag.inter_provincial is derived from the verified location (development assumption, pending owner confirmation) ----

    private static Dictionary<string, string> Spanning() => Case(district: "Puttalam, Anuradhapura", ds: "Kalpitiya, Nochchiyagama", location: "Along the district boundary");

    [Fact]
    public void InterProvincial_Derived_True_WhenTheVerifiedAreasAreInMoreThanOneProvince()
    {
        var evaluation = RoutingRuleEngine.Evaluate(Rules(), Spanning());
        Assert.Contains("INTER_PROVINCIAL_LC", evaluation.Added.Keys);
        Assert.Contains("PROVINCIAL_LC", evaluation.Replaced);
        Assert.Contains("FLAG-INTER-PROVINCIAL", evaluation.MatchedRuleIds);
        var stages = Build(Spanning(), RoutingRuleSetMerger.Apply(BasePolicy(), Rules()));
        Assert.Contains(stages, s => s.StageCode.Value == "INTER_PROVINCIAL_LC");
        Assert.DoesNotContain(stages, s => s.StageCode.Value == "PROVINCIAL_LC");
    }

    [Theory]
    [InlineData("Puttalam", "Kalpitiya")]
    [InlineData("Puttalam, Kurunegala", "Kalpitiya, Polgahawela")]   // two districts, one province
    public void InterProvincial_Derived_False_WhenEverythingIsInOneProvince(string district, string ds)
    {
        var evaluation = RoutingRuleEngine.Evaluate(Rules(), Case(district: district, ds: ds));
        Assert.DoesNotContain("INTER_PROVINCIAL_LC", evaluation.Added.Keys);
        Assert.DoesNotContain("FLAG-INTER-PROVINCIAL", evaluation.MatchedRuleIds);
        Assert.DoesNotContain(evaluation.Skipped, s => s.RuleId == "FLAG-INTER-PROVINCIAL");   // evaluated and false, not skipped
        Assert.Contains(Build(Case(district: district, ds: ds)), s => s.StageCode.Value == "PROVINCIAL_LC");
    }

    [Theory]
    [InlineData("Atlantis", "the district 'Atlantis' is not in the administrative-divisions reference")]
    [InlineData("Puttalam, Atlantis", "the district 'Atlantis' is not in the administrative-divisions reference")]
    public void InterProvincial_Unknown_DoesNotTrigger_AndSaysWhy(string district, string why)
    {
        var facts = Case(district: district); facts.Remove("divisional_secretariat_division");
        var evaluation = RoutingRuleEngine.Evaluate(Rules(), facts);
        Assert.DoesNotContain("INTER_PROVINCIAL_LC", evaluation.Added.Keys);
        var skipped = evaluation.Skipped.Single(s => s.RuleId == "FLAG-INTER-PROVINCIAL");
        Assert.False(skipped.Inactive);
        Assert.Contains(why, skipped.Reason);
        Assert.Contains("Provincial Land Commissioner stage is kept", skipped.Reason);
    }

    [Fact]
    public void InterProvincial_Unknown_WhenThereIsNoVerifiedDistrict_OrNoReference()
    {
        var noDistrict = Case(); noDistrict.Remove("district");
        Assert.Contains("no verified district", RoutingRuleEngine.Evaluate(Rules(), noDistrict).Skipped.Single(s => s.RuleId == "FLAG-INTER-PROVINCIAL").Reason);
        var noReference = RoutingRuleEngine.Evaluate(Rules() with { Geography = null }, Case());
        Assert.DoesNotContain("INTER_PROVINCIAL_LC", noReference.Added.Keys);
        Assert.Contains("no administrative-divisions reference", noReference.Skipped.Single(s => s.RuleId == "FLAG-INTER-PROVINCIAL").Reason);
    }

    [Fact]
    public void InterProvincial_Unknown_WhenADsDivisionIsNotInTheReference()
    {
        var facts = Case(district: "Puttalam", ds: "Kalpitiya, Nowhereville");
        Assert.Contains("Nowhereville", RoutingRuleEngine.Evaluate(Rules(), facts).Skipped.Single(s => s.RuleId == "FLAG-INTER-PROVINCIAL").Reason);
    }

    [Fact]
    public void InterProvincial_ASuppliedFalseFlag_IsNotOverriddenByTheDerivation()
    {
        var facts = Spanning(); facts["flag.inter_provincial"] = "false";
        Assert.DoesNotContain("INTER_PROVINCIAL_LC", RoutingRuleEngine.Evaluate(Rules(), facts).Added.Keys);
    }

    [Fact]
    public void InterProvincial_OnlyThatRuleChanged_AllOtherRuleIdsAndModesAreUnchanged()
    {
        var rules = Rules().Rules;
        Assert.Equal(55, rules.Count);
        Assert.Equal(["SUG-INSTITUTIONAL-MINISTRY"], rules.Where(r => !r.Active).Select(r => r.Id).ToList());
    }

    [Fact]
    public void TheRuleFileVersion_IsOnePointThree_AndThePublishedPolicyIsDerivedFromIt()
    {
        Assert.Equal("1.3", RoutingTestData.FileRules().Version);
        Assert.Equal("3.0-rules-1.3", Merged().Version);
    }

    [Fact]
    public void Company_AddsRegistrationDocumentsToTheEvidence_AnIndividualDoesNot()
    {
        var policy = Merged();
        Assert.Contains("Company registration documents", ProjectWorkflowGraph.RuleEvidence(policy, Case(applicant: "Private Limited Company")));
        Assert.Empty(ProjectWorkflowGraph.RuleEvidence(policy, Case(applicant: "Individual")));
    }

    [Fact]
    public void WhenTheInterProvincialFlagIsSupplied_TheGraphFollowsIt()
    {
        var facts = Case();
        facts["flag.inter_provincial"] = "true";   // a flag supplied as a verified fact is respected, never overridden by the derivation
        var stages = Build(facts, RoutingRuleSetMerger.Apply(BasePolicy(), Rules()));
        Assert.Contains(stages, s => s.StageCode.Value == "INTER_PROVINCIAL_LC");
        Assert.DoesNotContain(stages, s => s.StageCode.Value == "PROVINCIAL_LC");
        Assert.Contains("FLAG-INTER-PROVINCIAL", stages.Single(s => s.StageCode.Value == "INTER_PROVINCIAL_LC").ReasonDescription);
    }

    [Fact]
    public void TheBaseStagesKeepTheirOrder()
    {
        var codes = Build(Case(use: "Tourism")).Select(s => s.StageCode.Value).Where(c => !c.StartsWith("EXTERNAL_")).ToList();
        Assert.Equal(["DS", "SURVEY", "PROVINCIAL_LC", "VALUATION", "LCGD", "MINISTRY", "MINISTER"], codes);
    }

    [Fact]
    public void ExternalReviewsFollowDs_AndPrecedeSurvey()
    {
        var stages = Build(Case(use: "Tourism"));
        var ds = stages.Single(s => s.StageCode.Value == "DS");
        var survey = stages.Single(s => s.StageCode.Value == "SURVEY");
        foreach (var external in stages.Where(s => s.StageCode.Value.StartsWith("EXTERNAL_")))
        {
            Assert.Contains(ds.Id, external.Prerequisites);
            Assert.Contains(external.Id, survey.Prerequisites);
        }
    }

    [Fact]
    public void BuildPlan_ProducesAPlanForAnyDistrict()
    {
        var plan = StateLandGovernance.WorkflowGovernance.Application.Commands.WorkflowPlanningService.BuildPlan(
            Guid.NewGuid(), Guid.NewGuid(), Guid.Empty, Merged(), "binding", DateTime.UtcNow, Case(district: "Hambantota", ds: "Unlisted DS", use: "Tourism"));
        Assert.Contains(plan.Stages, s => s.InstitutionCode.Value == "TOURISM_DEVELOPMENT_AUTHORITY");
    }

    // ---- the file and the merge ----

    [Fact]
    public void TheMergedPolicy_IsANewVersion_WithTheSameIdentifier_AndTheNewInstitutions()
    {
        var baseline = BasePolicy();
        var merged = Merged();
        Assert.Equal(baseline.Identifier, merged.Identifier);
        Assert.NotEqual(baseline.Version, merged.Version);
        Assert.StartsWith(baseline.Version, merged.Version);
        Assert.Null(merged.ProjectRouting!.DistrictLandUseDataset);
        Assert.NotNull(merged.ProjectRouting.RuleSet);
        Assert.Equal(baseline.Institutions.Count + Rules().NewInstitutions.Count, merged.Institutions.Count);
        Assert.All(baseline.Institutions, code => Assert.Contains(code, merged.Institutions));
        // The existing mandatory institutions and their codes are untouched.
        Assert.Equal(baseline.Institutions, merged.Institutions.Take(baseline.Institutions.Count));
        // NAQDA already existed and is not listed as new.
        Assert.DoesNotContain(Rules().NewInstitutions, i => i.Code == "NATIONAL_AQUACULTURE_DEVELOPMENT_AUTHORITY");
    }

    [Fact]
    public void TheRuleFile_OnlyUsesInputsTheSystemHas_ForActiveRules()
    {
        // flag.inter_provincial is derived by the engine from the verified location (see DeriveInterProvincial); no other flag has a source.
        var available = new[] { "land_use", "applicant_category", "extent_acres", "district", "divisional_secretariat_division", "land_location", "flag.inter_provincial" };
        foreach (var rule in Rules().Rules.Where(r => r.Active))
            Assert.All(rule.When.Keys, key => Assert.Contains(key, available));
        // Every other rule that needs a flag is switched off.
        foreach (var rule in Rules().Rules.Where(r => r.When.Keys.Any(k => k.StartsWith("flag.") && k != "flag.inter_provincial")))
            Assert.False(rule.Active, rule.Id);
    }

    [Fact]
    public void TheRuleFile_CoversEveryRuleTheOwnerListed()
    {
        var ids = Rules().Rules.Select(r => r.Id).ToHashSet();
        foreach (var id in new[] { "BASE-AGRICULTURE", "EXTENT-LE-50", "EXTENT-GT-50", "LU-AGRICULTURE-AGRARIAN", "LU-PLANTATION", "LU-FISHERIES", "LU-TOURISM",
            "LU-COMMERCIAL-INDUSTRIAL", "LU-HOUSING", "LU-MINING", "LU-RENEWABLE-ENERGY", "LU-INSTITUTIONAL-LOCAL", "LU-LOGISTICS-PORTS",
            "FLAG-INTER-PROVINCIAL", "SUG-TOURISM-COAST", "SUG-TOURISM-ARCHAEOLOGY", "SUG-URBAN-UDA", "SUG-AGRICULTURE-IRRIGATION", "SUG-FOREST", "SUG-WILDLIFE",
            "SUG-MAHAWELI", "SUG-ROAD-RDA", "SUG-RAIL", "SUG-LANDSLIDE-NBRO", "SUG-WETLAND-CEA", "SUG-BOI-INVESTMENT", "SUG-COMPANY-BOI", "APPLICANT-COMPANY-DOCUMENTS" })
            Assert.Contains(id, ids);
    }

    [Fact]
    public void TheMergedPolicy_SurvivesTheDatabaseJsonRoundTrip_AndStillRoutesTheSame()
    {
        // The store keeps the whole policy as JSON using these options (PostgresWorkflowPlanningStore).
        var options = StateLandGovernance.WorkflowGovernance.Application.Commands.CaseScreeningService.JsonOptions;
        var stored = JsonSerializer.Serialize(Merged(), options);
        var loaded = JsonSerializer.Deserialize<RoutingPolicyDto>(stored, options)!;
        Assert.Equal(Rules().Rules.Count, loaded.ProjectRouting!.RuleSet!.Rules.Count);
        Assert.Equal(Rules().Rules.Count(r => !r.Active), loaded.ProjectRouting.RuleSet!.Rules.Count(r => !r.Active));
        var facts = Case(extent: "75", use: "Tourism");
        Assert.Equal(Build(facts).Select(s => s.StageCode.Value), Build(facts, loaded).Select(s => s.StageCode.Value));
        Assert.Equal(stored, JsonSerializer.Serialize(loaded, options));
    }

    [Fact]
    public void TheMerger_RejectsAMistakeInTheFile()
    {
        var rules = Rules();
        var first = rules.Rules[0];
        Assert.Throws<ArgumentException>(() => RoutingRuleSetMerger.Apply(BasePolicy(), rules with { Rules = [first with { Add = ["NOT_A_REAL_INSTITUTION"] }] }));
        Assert.Throws<ArgumentException>(() => RoutingRuleSetMerger.Apply(BasePolicy(), rules with { Rules = [first, first] }));
        Assert.Throws<ArgumentException>(() => RoutingRuleSetMerger.Apply(BasePolicy(), rules with { Rules = [first with { Active = false, InactiveReason = " " }] }));
        Assert.Throws<ArgumentException>(() => RoutingRuleSetMerger.Apply(BasePolicy(), rules with { Rules = [first with { Note = "" }] }));
        Assert.Throws<ArgumentException>(() => RoutingRuleSetMerger.Apply(BasePolicy(), rules with { Rules = [] }));
        Assert.Throws<ArgumentException>(() => RoutingRuleSetMerger.Apply(BasePolicy(), rules with { NewInstitutions = [new("DS", "Already there")] }));
        Assert.Throws<ArgumentException>(() => RoutingRuleSetMerger.Apply(BasePolicy(), rules with { Rules = [first with { When = new Dictionary<string, RoutingCondition> { ["land_use"] = new(AnyOf: ["no_such_category"]) } }] }));
        Assert.Throws<ArgumentException>(() => RoutingRuleSetMerger.Apply(BasePolicy(), rules with { Rules = [first with { When = new Dictionary<string, RoutingCondition> { ["flag.coastal_zone"] = new() } }] }));
        Assert.Throws<ArgumentException>(() => RoutingRuleSetMerger.Apply(BasePolicy() with { ProjectRouting = null }, rules));
    }

    [Fact]
    public void APolicyWithoutARuleSet_KeepsTheOriginalBehaviour()
    {
        // Policy 3.0 as already published: Puttalam local-area routing is unchanged, and Cabinet is still never invented.
        var stages = Build(Case(district: "Puttalam", ds: "Kalpitiya", location: "Kalpitiya", use: "Tourism", extent: "500"), BasePolicy());
        Assert.Contains(stages, s => s.InstitutionCode.Value == "COAST_CONSERVATION_DEPARTMENT");
        Assert.DoesNotContain(stages, s => s.StageCode.Value == "CABINET");
        Assert.Equal("MINISTER", stages.Single(s => s.IsFinalDecision).StageCode.Value);
    }
}
