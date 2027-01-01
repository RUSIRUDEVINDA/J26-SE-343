using StateLandGovernance.WorkflowGovernance.Application.Commands;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;

namespace StateLandGovernance.UnitTests.WorkflowGovernance.Application;

public sealed class RoutingGateTests
{
    private static readonly DateTime Now = new(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc);
    private static RoutingPolicyDto Policy(string version, DateTime from, DateTime? until = null, string id = "C3-ROUTING") =>
        new(id, version, "src", Guid.NewGuid(), from, until, new Dictionary<string, string>(), ["DS"], false, 1, 1, 1, "a", "b", "c", []);

    [Fact]
    public void An_older_open_version_does_not_make_the_newer_one_ambiguous()
    {
        var old = Policy("3.0-rules-1.1", new(2026, 12, 23, 0, 0, 0, DateTimeKind.Utc));
        var current = Policy("3.0-rules-1.3", new(2026, 12, 23, 0, 0, 0, DateTimeKind.Utc));
        Assert.Equal("3.0-rules-1.3", RoutingPolicyInForce.For([old, current], "C3-ROUTING", Now)!.Version);
        Assert.Equal("3.0-rules-1.3", RoutingPolicyInForce.For([current, old], "C3-ROUTING", Now)!.Version);
    }

    [Fact]
    public void The_newest_effective_from_wins_and_ended_or_future_versions_are_ignored()
    {
        var a = Policy("1", new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var b = Policy("2", new(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc));
        var ended = Policy("3", new(2026, 7, 1, 0, 0, 0, DateTimeKind.Utc), new(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc));
        var future = Policy("4", new(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var other = Policy("9", new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), id: "OTHER");
        Assert.Equal("2", RoutingPolicyInForce.For([a, b, ended, future, other], "C3-ROUTING", Now)!.Version);
        Assert.Null(RoutingPolicyInForce.For([ended, future], "C3-ROUTING", Now));
    }

    private static ProjectRoutingContext Context(bool mock) => new("src", "1", "SPATIAL-1", mock, ["Western"], new Dictionary<string, string>());

    [Fact]
    public void A_development_dataset_with_a_non_mock_screening_is_refused_by_default_and_allowed_only_when_enabled()
    {
        Assert.Contains("differs", ProjectWorkflowGraph.SourceBindingError(Context(true), null, false)!);
        Assert.Null(ProjectWorkflowGraph.SourceBindingError(Context(true), null, false, allowDevelopmentDataset: true));
    }

    [Fact]
    public void A_mock_screening_never_accepts_real_routing_even_when_the_option_is_on()
    {
        Assert.Contains("differs", ProjectWorkflowGraph.SourceBindingError(Context(false), null, true, allowDevelopmentDataset: true)!);
    }

    [Fact]
    public void Matching_mock_flags_still_need_the_exact_spatial_binding()
    {
        Assert.NotNull(ProjectWorkflowGraph.SourceBindingError(Context(true), null, true, allowDevelopmentDataset: true));
    }

    [Fact]
    public void The_provenance_option_is_off_by_default() => Assert.False(new RoutingProvenanceOptions().AllowDevelopmentDataset);
}
