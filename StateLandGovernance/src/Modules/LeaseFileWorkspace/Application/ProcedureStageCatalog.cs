namespace StateLandGovernance.LeaseFileWorkspace.Application;

public static class ProcedureStageCatalog
{
    private static readonly ProcedureStageDefinition[] AllStages =
    [
        new("dsIntake", ResidentialOnly: false, ConditionalMinister: false),
        new("qualification", ResidentialOnly: true, ConditionalMinister: false),
        new("dsVerification", ResidentialOnly: false, ConditionalMinister: false),
        new("lineAgencyConsents", ResidentialOnly: false, ConditionalMinister: false),
        new("dsRecommendation", ResidentialOnly: false, ConditionalMinister: false),
        new("districtSecretariat", ResidentialOnly: false, ConditionalMinister: false),
        new("provincialLandCommissioner", ResidentialOnly: false, ConditionalMinister: false),
        new("lcgdApproval", ResidentialOnly: false, ConditionalMinister: false),
        new("ministerApproval", ResidentialOnly: false, ConditionalMinister: true),
        new("leaseInstrumentIssued", ResidentialOnly: false, ConditionalMinister: false),
    ];

    public static IReadOnlyList<string> GetVisibleStages(
        string purpose,
        bool requiresMinisterApproval)
    {
        var isResidential = string.Equals(
            purpose,
            "Residential",
            StringComparison.OrdinalIgnoreCase);

        return AllStages
            .Where(s => !s.ResidentialOnly || isResidential)
            .Where(s => !s.ConditionalMinister || requiresMinisterApproval)
            .Select(s => s.Id)
            .ToArray();
    }

    public static bool IsKnownStage(string stageId) =>
        AllStages.Any(s => string.Equals(s.Id, stageId, StringComparison.Ordinal));

    public static string? GetNextStage(
        string currentStageId,
        IReadOnlyList<string> visibleStages)
    {
        for (var i = 0; i < visibleStages.Count; i++)
        {
            if (!string.Equals(visibleStages[i], currentStageId, StringComparison.Ordinal))
            {
                continue;
            }

            if (i >= visibleStages.Count - 1)
            {
                return null;
            }

            return visibleStages[i + 1];
        }

        return null;
    }

    public static int GetStageIndex(string stageId, IReadOnlyList<string> visibleStages) =>
        visibleStages.ToList()
            .FindIndex(id => string.Equals(id, stageId, StringComparison.Ordinal));

    private sealed record ProcedureStageDefinition(
        string Id,
        bool ResidentialOnly,
        bool ConditionalMinister);
}