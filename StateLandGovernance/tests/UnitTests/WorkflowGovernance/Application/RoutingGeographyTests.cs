namespace StateLandGovernance.UnitTests.WorkflowGovernance.Application;

using System.Text.Json;
using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;

/// <summary>The geography reference data and the area check: GN division, DS division, district and province must agree.</summary>
public sealed class RoutingGeographyTests
{
    private static RoutingGeography Geography => RoutingTestData.Geography();

    private static Dictionary<string, string> Case(string district, string ds, string? gn = null, string? province = null)
    {
        var facts = new Dictionary<string, string>
        {
            ["district"] = district, ["divisional_secretariat_division"] = ds, ["land_location"] = "Town", ["proposed_land_use"] = "Tourism",
            ["applicant_type"] = "Individual", ["land_extent"] = "10", ["land_extent_unit"] = "acres",
        };
        if (gn is not null) facts["gn_division"] = gn;
        if (province is not null) facts["province"] = province;
        return facts;
    }
    private static RuleEvaluation Evaluate(Dictionary<string, string> facts) => RoutingRuleEngine.Evaluate(RoutingTestData.Rules(), facts);

    // ---- the reference data and where it came from ----

    [Fact]
    public void TheReferenceFile_HasAllFourLevels_AndRecordsItsSourceAndVersion()
    {
        Assert.Equal(25, Geography.DistrictProvince.Count);
        Assert.Equal(9, Geography.DistrictProvince.Values.Distinct().Count());
        Assert.Equal(340, Geography.DsDivisions!.Count);
        Assert.InRange(Geography.DsDivisions.Sum(d => d.GnDivisions?.Count ?? 0), 13000, 14020);   // names are de-duplicated per DS; the file holds all 14,020 rows
        var source = Geography.Source!;
        Assert.Equal("SL-ADMIN-DIVISIONS", source.Identifier);
        Assert.Equal("sl-gnd-dsd-districts 2.0.1", source.Version);
        Assert.Equal(64, source.ArtefactSha256.Length);
        Assert.Contains("MIT", source.PackageLicence);
        Assert.Contains("not independently verified", source.Origin);
        Assert.True(source.IsDevelopmentMock);
        Assert.Contains("DEVELOPMENT REFERENCE ONLY", source.DataLicenceNote);
    }

    [Fact]
    public void TheReferenceFile_CountsMatchWhatItClaims_AndEveryRowIsConsistent()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(RoutingTestData.GeographyPath));
        var counts = document.RootElement.GetProperty("source").GetProperty("counts");
        Assert.Equal(counts.GetProperty("districts").GetInt32(), document.RootElement.GetProperty("districts").GetArrayLength());
        Assert.Equal(counts.GetProperty("dsDivisions").GetInt32(), document.RootElement.GetProperty("dsDivisions").GetArrayLength());
        var gnRows = document.RootElement.GetProperty("dsDivisions").EnumerateArray().Sum(d => d.GetProperty("gnDivisions").GetArrayLength());
        Assert.Equal(counts.GetProperty("gnDivisions").GetInt32(), gnRows);
        var codes = document.RootElement.GetProperty("dsDivisions").EnumerateArray().SelectMany(d => d.GetProperty("gnDivisions").EnumerateArray())
            .Select(g => g.GetProperty("code").GetString()).ToList();
        Assert.Equal(codes.Count, codes.Distinct().Count());                       // official GN codes are unique
        Assert.All(Geography.DsDivisions!, d => Assert.Contains(d.District, Geography.DistrictProvince.Keys));
    }

    [Fact]
    public void ThePuttalamDivisionsNowIncludeThoseTheReviewedSpreadsheetMissed()
    {
        var puttalam = Geography.DsDivisions!.Where(d => d.District == "Puttalam").Select(d => d.Name).ToList();
        Assert.Equal(16, puttalam.Count);
        foreach (var name in new[] { "Madampe", "Dankotuwa", "Nattandiya", "Wennappuwa", "Nawagattegama" }) Assert.Contains(name, puttalam);
    }

    [Fact]
    public void ThePolicyThatIsPublished_CarriesTheGeographyAndItsSource()
    {
        var merged = RoutingTestData.Merged();
        var stored = merged.ProjectRouting!.RuleSet!.Geography!;
        Assert.Equal(340, stored.DsDivisions!.Count);
        Assert.Equal("sl-gnd-dsd-districts 2.0.1", stored.Source!.Version);
        var options = CaseScreeningService.JsonOptions;
        var loaded = JsonSerializer.Deserialize<RoutingPolicyDto>(JsonSerializer.Serialize(merged, options), options)!;
        Assert.Equal(stored.Source, loaded.ProjectRouting!.RuleSet!.Geography!.Source);
        Assert.Equal(340, loaded.ProjectRouting.RuleSet.Geography!.DsDivisions!.Count);
    }

    [Fact]
    public void ThePublishedPolicy_StaysAReasonableSize()
    {
        // Every plan stores its policy, so a runaway size would be felt in every plan row.
        var bytes = JsonSerializer.SerializeToUtf8Bytes(RoutingTestData.Merged(), CaseScreeningService.JsonOptions).Length;
        Assert.InRange(bytes, 100_000, 2_000_000);
    }

    // ---- DS and district ----

    [Theory]
    [InlineData("Kurunegala", "Chilaw")]       // Puttalam
    [InlineData("Kurunegala", "Madampe")]      // Puttalam, and not in the reviewed spreadsheet: now caught
    [InlineData("Puttalam", "Kurunegala")]     // a district name used as the DS division of another district
    [InlineData("Galle", "Kaduwela")]          // Colombo
    public void ADsDivisionOfAnotherDistrict_IsBlocked(string district, string ds)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Evaluate(Case(district, ds)));
        Assert.Contains($"'{ds}'", ex.Message);
        Assert.Contains($"'{district}'", ex.Message);
        Assert.Contains("Correct the district or the Divisional Secretariat division", ex.Message);
    }

    [Theory]
    [InlineData("Puttalam", "Madampe")]
    [InlineData("Puttalam District", "Chilaw DS Division")]
    [InlineData("Colombo", "Kaduwela")]
    [InlineData("Kurunegala", "Polgahawela")]
    public void ADsDivisionInItsOwnDistrict_IsAccepted(string district, string ds) => Evaluate(Case(district, ds));

    [Fact]
    public void ASinhalaDistrictName_IsMatchedToItsDistrict()
    {
        var sinhala = RoutingTestData.Geography().DistrictAliases!["Puttalam"].Single();
        Evaluate(Case(sinhala, "Chilaw"));
        Assert.Throws<InvalidOperationException>(() => Evaluate(Case(sinhala, "Kaduwela")));
    }

    [Fact]
    public void ANameTheDataDoesNotKnow_IsNotChecked_ButAKnownDsInAnUnknownDistrictIsBlocked()
    {
        Evaluate(Case("Kurunegala", "A made-up division"));       // unknown DS: nothing to compare, so no block
        Evaluate(Case("Mars", "A made-up division"));
        // A known DS under a district the data does not recognise (for example a misspelling) is a mismatch the officer should correct.
        var ex = Assert.Throws<InvalidOperationException>(() => Evaluate(Case("Colmbo", "Kaduwela")));
        Assert.Contains("belongs to Colombo district", ex.Message);
    }

    [Fact]
    public void ADsNameSharedByTwoDistricts_OnlyBlocksWhenNeitherMatches()
    {
        var shared = new RoutingGeography(new Dictionary<string, string> { ["Alpha"] = "North", ["Beta"] = "South", ["Gamma"] = "East" }, null,
            [new("Same", [], "Alpha"), new("Same", [], "Beta")]);
        var rules = RoutingTestData.Rules() with { Geography = shared };
        RoutingRuleEngine.Evaluate(rules, Case("Alpha", "Same"));
        RoutingRuleEngine.Evaluate(rules, Case("Beta", "Same"));
        var ex = Assert.Throws<InvalidOperationException>(() => RoutingRuleEngine.Evaluate(rules, Case("Gamma", "Same")));
        Assert.Contains("Alpha or Beta district", ex.Message);
    }

    // ---- province ----

    [Theory]
    [InlineData("Kurunegala", "North-Western")]
    [InlineData("Kurunegala", "North Western Province")]
    [InlineData("Galle", "Southern")]
    public void AProvinceThatAgreesWithTheDistrict_IsAccepted(string district, string province) => Evaluate(Case(district, "Unlisted", province: province));

    [Theory]
    [InlineData("Kurunegala", "Southern", "North-Western")]
    [InlineData("Galle", "Western", "Southern")]
    public void AProvinceThatDisagreesWithTheDistrict_IsBlocked(string district, string province, string expected)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Evaluate(Case(district, "Unlisted", province: province)));
        Assert.Contains(expected, ex.Message);
        Assert.Contains("Correct the province or the district", ex.Message);
    }

    [Fact]
    public void TheProvinceIsTakenFromTheDistrict()
    {
        Assert.Equal("North-Western", Evaluate(Case("Kurunegala", "Polgahawela")).Province);
        Assert.Equal("Western", Evaluate(Case("Colombo", "Kaduwela")).Province);
    }

    // ---- GN division ----

    private static (string District, string Ds, string Gn, string OtherDs, string OtherGn) GnSample()
    {
        // Find two DS divisions in one district and a GN name that exists in only one of them.
        var divisions = Geography.DsDivisions!;
        foreach (var district in divisions.GroupBy(d => d.District).Where(g => g.Count() >= 2))
            foreach (var a in district)
                foreach (var b in district.Where(x => x != a))
                {
                    var onlyInA = a.GnDivisions!.FirstOrDefault(n => !divisions.Any(d => d != a && d.GnDivisions!.Contains(n, StringComparer.OrdinalIgnoreCase)));
                    var inB = b.GnDivisions!.FirstOrDefault(n => !divisions.Any(d => d != b && d.GnDivisions!.Contains(n, StringComparer.OrdinalIgnoreCase)));
                    if (onlyInA is not null && inB is not null) return (a.District, a.Name, onlyInA, b.Name, inB);
                }
        throw new InvalidOperationException("No usable sample in the reference data.");
    }

    [Fact]
    public void AGnDivisionInTheVerifiedDs_IsAccepted()
    {
        var s = GnSample();
        Evaluate(Case(s.District, s.Ds, gn: s.Gn));
    }

    [Fact]
    public void AGnDivisionOfAnotherDs_IsBlockedAndNamesWhereItBelongs()
    {
        var s = GnSample();
        var ex = Assert.Throws<InvalidOperationException>(() => Evaluate(Case(s.District, s.Ds, gn: s.OtherGn)));
        Assert.Contains($"'{s.OtherGn}'", ex.Message);
        Assert.Contains($"'{s.Ds}'", ex.Message);
        Assert.Contains($"{s.OtherDs} ({s.District} district)", ex.Message);
    }

    [Fact]
    public void AGnDivisionNameTheDataDoesNotKnow_AndACaseWithoutOne_AreNotChecked()
    {
        var s = GnSample();
        Evaluate(Case(s.District, s.Ds, gn: "An unlisted village"));
        Evaluate(Case(s.District, s.Ds));
    }

    [Fact]
    public void TheGnCheckAlsoAcceptsTheLongFactName()
    {
        var s = GnSample();
        var facts = Case(s.District, s.Ds); facts["grama_niladhari_division"] = s.OtherGn;
        Assert.Throws<InvalidOperationException>(() => Evaluate(facts));
    }

    [Fact]
    public void TheAreaCheckBlocksThePlanWithTheSameMessageThePlannerReports()
    {
        var s = GnSample();
        var ex = Assert.Throws<InvalidOperationException>(() => ProjectWorkflowGraph.Build(RoutingTestData.Merged(), "TEST", Case(s.District, s.Ds, gn: s.OtherGn)));
        Assert.Contains("Grama Niladhari", ex.Message);
    }

    // ---- loader and merger refuse a bad file ----

    private static string Mutate(Action<Dictionary<string, object?>> change)
    {
        var node = JsonSerializer.Deserialize<Dictionary<string, object?>>(File.ReadAllText(RoutingTestData.GeographyPath))!;
        change(node);
        return JsonSerializer.Serialize(node);
    }

    [Fact]
    public void TheLoader_RejectsAFileThatDisagreesWithItself()
    {
        Assert.Throws<ArgumentException>(() => GeographyReference.Parse(Mutate(n => n.Remove("source"))));
        Assert.Throws<ArgumentException>(() => GeographyReference.Parse(Mutate(n => n["districts"] = new object[0])));
        Assert.Throws<ArgumentException>(() => GeographyReference.Parse(Mutate(n => n["dsDivisions"] = new object[0])));
        Assert.Throws<ArgumentException>(() => GeographyReference.Parse(Mutate(n => n["provinces"] = new[] { "Only one" })));
        Assert.Throws<ArgumentException>(() => GeographyReference.Parse("not json"));
        Assert.Throws<ArgumentException>(() => GeographyReference.Parse(Mutate(n =>
        {
            var districts = JsonSerializer.Deserialize<List<Dictionary<string, object?>>>(JsonSerializer.Serialize(n["dsDivisions"]))!;
            districts[0]["district"] = "Atlantis";
            n["dsDivisions"] = districts;
        })));
        Assert.Throws<ArgumentException>(() => GeographyReference.Parse(Mutate(n =>
        {
            var divisions = JsonSerializer.Deserialize<List<Dictionary<string, object?>>>(JsonSerializer.Serialize(n["dsDivisions"]))!;
            divisions.Add(divisions[0]);
            n["dsDivisions"] = divisions;
        })));
    }

    [Fact]
    public void TheMerger_RequiresTheGeography_SoTheAreaCheckCannotBeSilentlyLost()
    {
        var ex = Assert.Throws<ArgumentException>(() => RoutingRuleSetMerger.Apply(RoutingTestData.BasePolicy(), RoutingTestData.FileRules()));
        Assert.Contains("geography reference file", ex.Message);
        Assert.Throws<ArgumentException>(() => RoutingRuleSetMerger.Apply(RoutingTestData.BasePolicy(), RoutingTestData.Rules() with { Geography = Geography with { Source = null } }));
    }

    [Fact]
    public void APolicyWithoutARuleSet_KeepsTheOldPuttalamBehaviour()
    {
        var facts = Case("Puttalam", "Kalpitiya");
        var stages = ProjectWorkflowGraph.Build(RoutingTestData.BasePolicy(), "TEST", facts);
        Assert.Contains(stages, s => s.InstitutionCode.Value == "COAST_CONSERVATION_DEPARTMENT" || s.StageCode.Value == "DS");
    }
}
