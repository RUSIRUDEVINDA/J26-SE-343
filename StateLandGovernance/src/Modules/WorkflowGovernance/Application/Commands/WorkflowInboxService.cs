namespace StateLandGovernance.WorkflowGovernance.Application.Commands;

using System.Globalization;
using System.Text.RegularExpressions;
using StateLandGovernance.WorkflowGovernance.Application.DTOs;
using StateLandGovernance.WorkflowGovernance.Application.Interfaces;
using StateLandGovernance.WorkflowGovernance.Application.Mappings;
using StateLandGovernance.WorkflowGovernance.Domain.WorkflowExecution;

/// <summary>
/// The institution inbox: stages across cases that belong to the caller's own institution. Waiting means the
/// stage is ready or in progress; decided means it has a decision made in the recent window. Approvals keep
/// using the existing decide action; this service only reads.
/// </summary>
public sealed partial class WorkflowInboxService(IWorkflowInboxReader reader, IDocumentAnalysisRepository analyses)
{
    public static readonly TimeSpan RecentlyDecidedWindow = TimeSpan.FromDays(30);
    public const string Waiting = "waiting", Decided = "decided", All = "all";
    public const string DueDateNotSet = "not set";
    /// <summary>Development assumption, pending owner confirmation: the due date is the stage start plus the step's configured target days. No default is invented; with no configured days it is "not set".</summary>
    public const string DueDateDerived = "derived: stage start + the step's configured days (development assumption)";

    [GeneratedRegex(@"Added by rule ([^\s:]+):")]
    private static partial Regex RuleMarker();

    public async Task<IReadOnlyList<InstitutionInboxItemDto>> ListAsync(IEnumerable<string> institutionClaims, string? filter,
        DateTime nowUtc, CancellationToken ct)
    {
        var mine = institutionClaims.Select(InstitutionAliases.Canonical).Where(c => c.Length > 0).ToHashSet(StringComparer.Ordinal);
        if (mine.Count == 0) return [];
        var mode = (filter ?? All).Trim().ToLowerInvariant() is Waiting or Decided ? filter!.Trim().ToLowerInvariant() : All;
        var items = new List<InstitutionInboxItemDto>();
        var factCache = new Dictionary<Guid, IReadOnlyDictionary<string, string>>();
        foreach (var row in await reader.ListAsync(ct))
        {
            // Exact match on the canonical code. Another institution's stages are never even considered.
            var stages = row.Execution.Stages.Where(s => mine.Contains(InstitutionAliases.Canonical(s.Definition.InstitutionCode.Value))).ToList();
            if (stages.Count == 0) continue;
            IReadOnlyDictionary<string, string>? facts = null;
            foreach (var stage in stages)
            {
                var decided = stage.Decision is not null;
                var waiting = !decided && stage.Status is WorkflowStageExecutionStatus.Ready or WorkflowStageExecutionStatus.InProgress;
                if (!waiting && !(decided && nowUtc - stage.Decision!.DecidedAt <= RecentlyDecidedWindow)) continue;
                if (mode == Waiting && !waiting) continue;
                if (mode == Decided && !decided) continue;
                facts ??= await FactsAsync(row.SnapshotId, factCache, ct);
                var since = stage.StartedAt ?? row.Execution.StartedAt;
                var end = decided ? stage.Decision!.DecidedAt : nowUtc;
                var rules = RuleMarker().Matches(stage.Definition.ReasonDescription ?? "").Select(m => m.Groups[1].Value).Distinct().ToArray();
                var days = stage.Definition.TargetDurationDays;
                items.Add(new(row.CaseId, row.ApplicationReference, Fact(facts, "proposed_land_use"), Extent(facts), Fact(facts, "district"),
                    stage.Definition.StageId.Value, stage.Definition.StageCode.Value, Humanise(stage.Definition.StageCode.Value),
                    stage.Definition.InstitutionCode.Value, decided ? "Decided" : "Waiting", stage.Decision?.Outcome.ToString(),
                    since, Math.Round(Math.Max(0, (end - since).TotalHours), 1), stage.Decision?.DecidedAt, rules,
                    Fact(facts, "requested_lease_period"), Fact(facts, "project_purpose"),
                    days is > 0 ? since.AddDays(days.Value) : null, days is > 0 ? DueDateDerived : DueDateNotSet));
            }
        }
        // Longest-waiting first for work still to do; most recent first for decided ones.
        return items.OrderBy(i => i.Status == "Waiting" ? 0 : 1)
            .ThenByDescending(i => i.Status == "Waiting" ? i.WaitingHours : 0)
            .ThenByDescending(i => i.DecidedAtUtc ?? DateTime.MinValue).ToList();
    }

    private async Task<IReadOnlyDictionary<string, string>> FactsAsync(Guid snapshotId, Dictionary<Guid, IReadOnlyDictionary<string, string>> cache, CancellationToken ct)
    {
        if (snapshotId == Guid.Empty) return new Dictionary<string, string>();
        if (cache.TryGetValue(snapshotId, out var cached)) return cached;
        var snapshot = await analyses.GetSnapshotByIdAsync(new(snapshotId), ct);
        IReadOnlyDictionary<string, string> facts = snapshot is null ? new Dictionary<string, string>()
            : FactVerificationMapper.ToDto(snapshot).Entries.Where(e => e.EffectiveValue is not null)
                .GroupBy(e => e.FactCode).ToDictionary(g => g.Key, g => g.First().EffectiveValue!.CanonicalValue);
        cache[snapshotId] = facts;
        return facts;
    }

    private static string? Fact(IReadOnlyDictionary<string, string> facts, string key) =>
        facts.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;

    private static string? Extent(IReadOnlyDictionary<string, string> facts) =>
        Fact(facts, "land_extent") is { } amount ? (amount + " " + (Fact(facts, "land_extent_unit") ?? "")).Trim() : null;

    /// <summary>"EXTERNAL_DEPARTMENT_OF_AGRICULTURE" becomes "Department Of Agriculture".</summary>
    public static string Humanise(string code)
    {
        var text = code.StartsWith("EXTERNAL_", StringComparison.Ordinal) ? code["EXTERNAL_".Length..] : code;
        return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(text.Replace('_', ' ').ToLowerInvariant());
    }
}
