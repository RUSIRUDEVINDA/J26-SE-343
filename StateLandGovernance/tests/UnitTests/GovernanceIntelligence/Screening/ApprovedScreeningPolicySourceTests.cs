using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using StateLandGovernance.GovernanceIntelligence.Application.Interfaces;
using StateLandGovernance.GovernanceIntelligence.Domain.Services;
using StateLandGovernance.GovernanceIntelligence.Domain.ValueObjects;
using StateLandGovernance.GovernanceIntelligence.Infrastructure.Repositories;
using Xunit;

namespace StateLandGovernance.UnitTests.GovernanceIntelligence.Screening;

public class ApprovedScreeningPolicySourceTests
{
    private static readonly ComplianceRuleDefinition[] Approved = NpdRuleCatalogue.GetDefaultRuleDefinitions()
        .OrderBy(r => r.RuleCode, StringComparer.Ordinal).ThenBy(r => r.RuleVersion, StringComparer.Ordinal).ToArray();

    [Fact]
    public async Task Unchanged_catalogue_is_accepted_under_its_pinned_hash()
    {
        var policy = await Read(Approved);

        Assert.NotNull(policy);
        Assert.Equal(Approved.Length, policy.Rules.Count);
        Assert.Equal("TEST-1:" + Digest(Approved), policy.Version);
    }

    [Theory]
    [InlineData("description")]
    [InlineData("severity")]
    [InlineData("blocking")]
    [InlineData("version")]
    [InlineData("source")]
    [InlineData("parameter")]
    [InlineData("removed")]
    [InlineData("added")]
    public async Task Any_change_to_the_approved_rules_is_rejected(string change)
    {
        var first = Approved[0];
        ComplianceRuleDefinition[] edited = change switch
        {
            "description" => With(first with { Description = first.Description + " " }),
            "severity" => With(first with { Severity = first.Severity + "X" }),
            "blocking" => With(first with { IsBlocking = !first.IsBlocking }),
            "version" => With(first with { RuleVersion = first.RuleVersion + ".1" }),
            "source" => With(first with { SourceReference = first.SourceReference with { SourceSection = "Edited section" } }),
            "parameter" => With(first with { Parameters = new Dictionary<string, string> { ["limit"] = "1" } }),
            "removed" => Approved[1..],
            _ => [.. Approved, first with { RuleCode = "ZZZ-NEW-001" }]
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => Read(edited));
    }

    private static ComplianceRuleDefinition[] With(ComplianceRuleDefinition replacement) => [replacement, .. Approved[1..]];

    private static string Digest(IEnumerable<ComplianceRuleDefinition> rules) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        JsonSerializer.Serialize(rules, new JsonSerializerOptions(JsonSerializerDefaults.Web))))).ToLowerInvariant();

    private static Task<StateLandGovernance.GovernanceIntelligence.Application.Screening.Interfaces.ApprovedScreeningPolicy?> Read(ComplianceRuleDefinition[] active)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["GovernanceIntelligence:Screening:ApprovedPolicy:SourceReference"] = "TEST ONLY",
            ["GovernanceIntelligence:Screening:ApprovedPolicy:Version"] = "TEST-1",
            ["GovernanceIntelligence:Screening:ApprovedPolicy:RulesSha256"] = Digest(Approved)
        }).Build();
        return new ApprovedScreeningPolicySource(new Catalogue(active), configuration).ReadAsync(DateTime.UtcNow, default);
    }

    private sealed class Catalogue(IReadOnlyList<ComplianceRuleDefinition> rules) : IComplianceRuleCatalogue
    {
        public Task<IReadOnlyList<ComplianceRuleDefinition>> GetActiveRulesAsync(DateTime evaluationTimestamp, CancellationToken cancellationToken = default)
            => Task.FromResult(rules);
    }
}
