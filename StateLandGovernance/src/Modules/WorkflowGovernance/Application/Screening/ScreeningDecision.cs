namespace StateLandGovernance.WorkflowGovernance.Application.Screening;

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

/// <summary>What C3 does with a C4 assessment. C4 reports; C3 decides what happens next. AI never decides.</summary>
public static class ScreeningDecisionKinds
{
    public const string Cleared = "Cleared";
    /// <summary>An applicable rule lacks input. Back to the officer or the system. The Commissioner is not asked.</summary>
    public const string NeedsMoreInformation = "NeedsMoreInformation";
    /// <summary>A rule is non-compliant, needs review, or the result carries conditions. Findings are recorded and the case stops for the Commissioner.</summary>
    public const string CommissionerReview = "CommissionerReview";
}

/// <summary>
/// The decision derived from one stored, current C4 assessment. <see cref="Conditions"/> are recorded on the case and are never applied automatically.
/// </summary>
public sealed record ScreeningDecision(string Kind, Guid AssessmentId, string? ReasonCode, string Reason,
    IReadOnlyList<string> Conditions, IReadOnlyList<string> MissingRuleInputs, IReadOnlyList<string> RuleCodes, bool ApplicabilityPendingConfirmation,
    IReadOnlyList<string>? ConfirmedOutsideScreening = null);

/// <summary>C4 always lists these two items as "InsufficientInformation" and says another office confirms them: the officer for eligibility, the Land
/// Commissioner's office for the allocation route (OrchestrateGovernanceScreeningCommand.cs, "Applicant Eligibility" and "Allocation Route"). They have no
/// input C3 could supply, are neither blocking nor review items, and do not change C4's overall status. C3 lists them for the officer and does not hold the
/// case on them. This does not override a C4 gate: C4 itself does not gate on them.</summary>
public static class ConfirmedOutsideScreeningItems
{
    public static readonly IReadOnlyList<string> ItemNames = ["Applicant Eligibility", "Allocation Route"];
    public static bool Is(string itemName, string status, bool blocking, bool review) =>
        status == "InsufficientInformation" && !blocking && !review && ItemNames.Contains(itemName, StringComparer.Ordinal);
}

/// <summary>
/// Which of the 24 national planning rules apply. Development assumption, pending confirmation by Mr. T. Galappaththi, Assistant Commissioner of
/// Lands: all 24 apply. C4's draft Yes/Unsure sheet is deliberately not used to mark any rule "not applicable".
/// </summary>
public sealed record ScreeningRuleApplicability(IReadOnlyDictionary<string, bool> Rules, bool PendingConfirmation, string Label, string Profile = "default")
{
    public const string DefaultProfile = "default";
    public const string DemoProfile = "demo";
    public bool IsDefaultProfile => string.Equals(Profile, DefaultProfile, StringComparison.OrdinalIgnoreCase);
    public const string PendingLabel = "Development assumption: all 24 rules apply, pending confirmation by Mr. T. Galappaththi, Assistant Commissioner of Lands.";
    public static readonly string[] NpdRuleCodes =
    [
        "NPD-BUD-001", "NPD-CONS-001", "NPD-DRR-001", "NPD-ECO-001", "NPD-EVD-001", "NPD-FIN-001", "NPD-FIN-002", "NPD-IMP-001",
        "NPD-IMPACT-001", "NPD-LAND-001", "NPD-LOC-001", "NPD-ME-001", "NPD-POL-001", "NPD-RAT-001", "NPD-READY-001", "NPD-RESULT-001",
        "NPD-RISK-001", "NPD-SOC-001", "NPD-SOC-002", "NPD-SOC-003", "NPD-STK-001", "NPD-STK-002", "NPD-SUST-001", "NPD-SUST-002"
    ];

    public static ScreeningRuleApplicability AllApply { get; } =
        new(NpdRuleCodes.ToDictionary(c => c, _ => true, StringComparer.OrdinalIgnoreCase), true, PendingLabel);

    public bool Applies(string ruleCode) => !Rules.TryGetValue(ruleCode, out var applies) || applies;
    public bool IsListed(string ruleCode) => Rules.ContainsKey(ruleCode);

    /// <summary>Reads <c>{ "profile": "default", "pendingConfirmation": true, "label": "...", "rules": [ { "code": "NPD-LOC-001", "applies": true } ] }</c>. Anything unreadable means all apply.</summary>
    public static ScreeningRuleApplicability FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return AllApply;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var rules = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            if (root.TryGetProperty("rules", out var list) && list.ValueKind == JsonValueKind.Array)
                foreach (var item in list.EnumerateArray())
                    if (item.TryGetProperty("code", out var code) && code.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(code.GetString()))
                        rules[code.GetString()!.Trim()] = !item.TryGetProperty("applies", out var applies) || applies.ValueKind != JsonValueKind.False;
            if (rules.Count == 0) return AllApply;
            var pending = !root.TryGetProperty("pendingConfirmation", out var p) || p.ValueKind != JsonValueKind.False;
            var label = root.TryGetProperty("label", out var l) && l.ValueKind == JsonValueKind.String ? l.GetString()! : PendingLabel;
            var profile = root.TryGetProperty("profile", out var pr) && pr.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(pr.GetString()) ? pr.GetString()!.Trim() : DefaultProfile;
            return new(rules, pending, label, profile);
        }
        catch (JsonException) { return AllApply; }
    }
}

public static class ScreeningDecisionMapper
{
    private const string Source = "ScreeningDecision";

    /// <summary>
    /// Maps one C4 assessment to what C3 does next. A rule listed as not applicable is ignored. Precedence follows C4's own: a definite problem
    /// (blocking, non-compliant, conflict) goes to the Commissioner even while inputs are missing; otherwise a missing input on an applicable
    /// rule keeps the case with the officer, because an incomplete assessment is not put in front of the Commissioner; only then do review
    /// and conditions refer the case.
    /// </summary>
    public static ScreeningDecision Decide(JsonElement assessment, ScreeningRuleApplicability applicability)
    {
        var assessmentId = assessment.TryGetProperty("assessmentId", out var id) && id.TryGetGuid(out var parsed) ? parsed : Guid.Empty;
        var overall = Text(assessment, "overallStatus") ?? "";
        var conditions = new List<string>();
        if (assessment.TryGetProperty("requiredConditions", out var required) && required.ValueKind == JsonValueKind.Array)
            conditions.AddRange(required.EnumerateArray().Where(c => c.ValueKind == JsonValueKind.String).Select(c => c.GetString()!).Where(c => c.Length > 0));

        var outside = new List<string>(); var problems = new List<(string Code, string Status, string Detail)>(); var missing = new List<string>(); var codes = new List<string>(); var ignored = 0;
        if (assessment.TryGetProperty("consolidatedFindings", out var findings) && findings.ValueKind == JsonValueKind.Array)
            foreach (var f in findings.EnumerateArray())
            {
                var code = Text(f, "itemName") ?? ""; var status = Text(f, "status") ?? ""; var detail = Text(f, "details") ?? "";
                var blocking = f.TryGetProperty("isBlocking", out var b) && b.ValueKind == JsonValueKind.True;
                var review = f.TryGetProperty("requiresHumanReview", out var r) && r.ValueKind == JsonValueKind.True;
                var isNpd = code.StartsWith("NPD-", StringComparison.OrdinalIgnoreCase);
                var isAdvisoryLease = code.StartsWith("LEASE-", StringComparison.OrdinalIgnoreCase);
                if (status is "Compliant" or "Clear" or "NotApplicable") continue;
                if (isNpd && !applicability.Applies(code)) { ignored++; continue; }
                if (ConfirmedOutsideScreeningItems.Is(code, status, blocking, review)) { outside.Add($"{code}: {detail}".Trim().TrimEnd(':')); continue; }
                if (status == "InsufficientInformation")
                {
                    // The six LEASE-* rules are advisory and C3 does not supply LeaseFacts yet: they never hold a case.
                    if (isAdvisoryLease) continue;
                    missing.Add($"{code}: {detail}".Trim().TrimEnd(':')); continue;
                }
                if (isAdvisoryLease && !blocking && status != "NonCompliant") continue;
                if (blocking || review || status is "NonCompliant" or "ConflictDetected" or "RequiresReview" or "RequiresHumanReview" or "Conditional")
                { problems.Add((code, status, detail)); codes.Add(code); if (status == "Conditional" && detail.Length > 0) conditions.Add($"{code}: {detail}"); }
            }

        string kind, reasonCode, reason;
        var definite = problems.Where(p => p.Status is "NonCompliant" or "ConflictDetected").ToList();
        var softProblems = problems.Count > 0 && definite.Count == 0 && missing.Count > 0;
        if (problems.Count > 0 && !softProblems)
        {
            kind = ScreeningDecisionKinds.CommissionerReview;
            reasonCode = problems.Any(p => p.Status is "NonCompliant" or "ConflictDetected") ? "C4_BLOCKED"
                : problems.Any(p => p.Status == "Conditional") && !problems.Any(p => p.Status is "RequiresReview" or "RequiresHumanReview") ? "C4_RECOMMENDED_WITH_CONDITIONS" : "C4_REQUIRES_REVIEW";
            reason = $"C4 screening needs the Commissioner's review: {string.Join("; ", problems.Take(6).Select(p => $"{p.Code} {p.Status}"))}" + (problems.Count > 6 ? $" and {problems.Count - 6} more" : "") + ".";
        }
        else if (missing.Count > 0)
        {
            kind = ScreeningDecisionKinds.NeedsMoreInformation; reasonCode = "C4_INSUFFICIENT_INFORMATION";
            reason = $"{missing.Count} applicable rule(s) lack the input C4 needs. The officer or the system must supply it.";
        }
        else if (overall == "Cleared" || ignored > 0)
        { kind = ScreeningDecisionKinds.Cleared; reasonCode = "C4_CLEARED"; reason = ignored > 0 && overall != "Cleared" ? "Every applicable rule is satisfied; rules marked not applicable were ignored." : "Every applicable rule is satisfied."; }
        else if (overall == "InsufficientInformation")
        { kind = ScreeningDecisionKinds.NeedsMoreInformation; reasonCode = "C4_INSUFFICIENT_INFORMATION"; reason = "C4 reports insufficient information."; missing.Add("C4 reported insufficient information without naming a rule."); }
        else if (overall is "Blocked" or "RequiresReview" or "RecommendedWithConditions")
        {
            kind = ScreeningDecisionKinds.CommissionerReview;
            reasonCode = overall == "Blocked" ? "C4_BLOCKED" : overall == "RequiresReview" ? "C4_REQUIRES_REVIEW" : "C4_RECOMMENDED_WITH_CONDITIONS";
            reason = $"C4 overall status is {overall}.";
        }
        else { kind = ScreeningDecisionKinds.NeedsMoreInformation; reasonCode = "C4_STATUS_UNKNOWN"; reason = "C4 returned a status C3 does not recognise; it is not treated as cleared."; missing.Add(reason); }

        return new(kind, assessmentId, reasonCode, reason, conditions.Distinct().ToList(), missing, codes.Distinct().ToList(), applicability.PendingConfirmation, outside);
    }

    /// <summary>The same assessment always gives the same referral correlation id, so a repeat never records a second referral.</summary>
    public static Guid CorrelationFor(Guid assessmentId) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"{Source}:{assessmentId:D}")).AsSpan(0, 16));

    public static string SourceName => Source;

    private static string? Text(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
