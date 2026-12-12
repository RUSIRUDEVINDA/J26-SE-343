using Microsoft.EntityFrameworkCore;
using StateLandGovernance.LeaseFileWorkspace.Application;
using StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence;
using StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence.Entities;

namespace StateLandGovernance.LeaseFileWorkspace.Infrastructure;

public sealed class LeaseFileWorkspaceService : ILeaseFileWorkspaceService
{
    private readonly LeaseFileWorkspaceDbContext _db;

    public LeaseFileWorkspaceService(LeaseFileWorkspaceDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<LeaseFileSummaryDto>> SearchFilesAsync(
        LeaseFileSearchQueryDto query,
        CancellationToken cancellationToken = default)
    {
        var q = _db.LeaseFiles.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(query.Id))
        {
            var id = query.Id.Trim();
            q = q.Where(f => EF.Functions.ILike(f.Id, $"%{id}%"));
        }

        if (!string.IsNullOrWhiteSpace(query.Name))
        {
            var name = query.Name.Trim();
            q = q.Where(f => EF.Functions.ILike(f.Name, $"%{name}%"));
        }

        if (!string.IsNullOrWhiteSpace(query.LeadFile))
        {
            var lead = query.LeadFile.Trim();
            q = q.Where(f => EF.Functions.ILike(f.LeadFileNo, $"%{lead}%"));
        }

        if (!string.IsNullOrWhiteSpace(query.District))
        {
            q = q.Where(f => f.District == query.District);
        }

        if (!string.IsNullOrWhiteSpace(query.Ds))
        {
            q = q.Where(f => f.DivisionalSecretariat == query.Ds);
        }

        return await q
            .OrderBy(f => f.Id)
            .Select(f => new LeaseFileSummaryDto(
                f.Id,
                f.Name,
                f.LeadFileNo,
                f.District,
                f.DivisionalSecretariat,
                f.Purpose,
                f.ProcedureStage))
            .ToListAsync(cancellationToken);
    }

    public async Task<LeaseFileDetailDto?> GetFileAsync(
        string fileId,
        CancellationToken cancellationToken = default)
    {
        var file = await _db.LeaseFiles
            .AsNoTracking()
            .Include(f => f.Clearances)
            .FirstOrDefaultAsync(f => f.Id == fileId, cancellationToken);

        return file is null ? null : MapDetail(file);
    }

    public async Task<LeaseFileWorkflowDto> GetWorkflowAsync(
        string fileId,
        string actorId,
        CancellationToken cancellationToken = default)
    {
        var file = await _db.LeaseFiles
            .AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == fileId, cancellationToken);

        if (file is null)
        {
            throw new KeyNotFoundException($"Lease file '{fileId}' was not found.");
        }

        var session = await _db.WorkflowSessions
            .FirstOrDefaultAsync(
                s => s.LeaseFileId == fileId && s.ActorId == actorId,
                cancellationToken);

        if (session is null)
        {
            return BuildDefaultWorkflow(file, actorId);
        }

        return MapWorkflow(session);
    }

    public async Task<LeaseFileWorkflowDto> UpsertWorkflowAsync(
        string fileId,
        string actorId,
        UpdateLeaseFileWorkflowDto update,
        CancellationToken cancellationToken = default)
    {
        var file = await _db.LeaseFiles
            .AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == fileId, cancellationToken);

        if (file is null)
        {
            throw new KeyNotFoundException($"Lease file '{fileId}' was not found.");
        }

        var session = await _db.WorkflowSessions
            .FirstOrDefaultAsync(
                s => s.LeaseFileId == fileId && s.ActorId == actorId,
                cancellationToken);

        var access = session is null
            ? SeedAccessFromFile(file)
            : LeaseFileWorkspaceJson.ReadBoolMap(session.AccessCheckedJson);

        var include = session is null
            ? new Dictionary<string, bool>()
            : LeaseFileWorkspaceJson.ReadBoolMap(session.IncludeCheckedJson);

        if (update.AccessChecked is not null)
        {
            access = update.AccessChecked.ToDictionary(
                x => x.Key,
                x => x.Value,
                StringComparer.Ordinal);
        }

        if (update.IncludeChecked is not null)
        {
            include = update.IncludeChecked.ToDictionary(
                x => x.Key,
                x => x.Value,
                StringComparer.Ordinal);
        }

        var dsRecommendation = session?.DsRecommendation ?? "";
        if (update.DsRecommendation is not null)
        {
            dsRecommendation = NormalizeDsRecommendation(update.DsRecommendation);
        }

        var intakeStepDone = update.IntakeStepDone ?? session?.IntakeStepDone ?? false;
        var clearanceStepDone = update.ClearanceStepDone ?? session?.ClearanceStepDone ?? false;

        if (intakeStepDone)
        {
            ValidateIntakeEssentials(file.Purpose, access);
        }

        if (clearanceStepDone && dsRecommendation != "recommend")
        {
            throw new InvalidOperationException(
                "Clearance step requires a DS recommendation of 'recommend'.");
        }

        var purposeOverride = update.PurposeOverride ?? session?.PurposeOverride;

        if (session is null)
        {
            session = new LeaseFileWorkflowSessionEntity
            {
                LeaseFileId = fileId,
                ActorId = actorId,
            };
            _db.WorkflowSessions.Add(session);
        }

        session.AccessCheckedJson = LeaseFileWorkspaceJson.WriteBoolMap(access);
        session.IncludeCheckedJson = LeaseFileWorkspaceJson.WriteBoolMap(include);
        session.DsRecommendation = dsRecommendation;
        session.IntakeStepDone = intakeStepDone;
        session.ClearanceStepDone = clearanceStepDone;
        session.PurposeOverride = purposeOverride;
        session.UpdatedUtc = DateTimeOffset.UtcNow;

        await _db.SaveChangesAsync(cancellationToken);

        return MapWorkflow(session);
    }

    private static Dictionary<string, bool> SeedAccessFromFile(LeaseFileEntity file)
    {
        var map = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var id in LeaseFileWorkspaceJson.ReadStringList(file.DefaultIntakeCheckedIdsJson))
        {
            map[id] = true;
        }

        return map;
    }

    private static LeaseFileWorkflowDto BuildDefaultWorkflow(
        LeaseFileEntity file,
        string actorId) =>
        new(
            file.Id,
            actorId,
            SeedAccessFromFile(file),
            new Dictionary<string, bool>(),
            "",
            false,
            false,
            null,
            DateTimeOffset.UtcNow);

    private static LeaseFileWorkflowDto MapWorkflow(LeaseFileWorkflowSessionEntity session) =>
        new(
            session.LeaseFileId,
            session.ActorId,
            LeaseFileWorkspaceJson.ReadBoolMap(session.AccessCheckedJson),
            LeaseFileWorkspaceJson.ReadBoolMap(session.IncludeCheckedJson),
            session.DsRecommendation,
            session.IntakeStepDone,
            session.ClearanceStepDone,
            session.PurposeOverride,
            session.UpdatedUtc);

    private static LeaseFileDetailDto MapDetail(LeaseFileEntity file)
    {
        var byPanel = file.Clearances
            .OrderBy(c => c.SortOrder)
            .GroupBy(c => c.Panel, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        List<LeaseFileClearanceRowDto> Rows(string panel) =>
            byPanel.TryGetValue(panel, out var rows)
                ? rows
                    .Select(r => new LeaseFileClearanceRowDto(
                        r.ExternalId,
                        r.Reference,
                        r.Summary))
                    .ToList()
                : [];

        return new LeaseFileDetailDto(
            file.Id,
            file.Name,
            file.LeadFileNo,
            file.District,
            file.DivisionalSecretariat,
            file.GnDivision,
            file.IdNo,
            file.DsFileNo,
            file.DsFileYear,
            file.ProvFileNo,
            file.ProvFileYear,
            file.LeadFileNoDetail,
            file.LeadFileYear,
            file.Purpose,
            file.ProcedureStage,
            file.RequiresMinisterApproval,
            file.KachcharyQualified,
            new LeaseFileClearanceSnapshotsDto(
                Rows("ds"),
                Rows("plc"),
                Rows("lcgd"),
                Rows("other")),
            LeaseFileWorkspaceJson.ReadStringList(file.DefaultIntakeCheckedIdsJson));
    }

    private static string NormalizeDsRecommendation(string value) =>
        value.Trim().ToLowerInvariant() switch
        {
            "recommend" => "recommend",
            "not" => "not",
            _ => "",
        };

    internal static void ValidateIntakeEssentials(
        string purpose,
        IReadOnlyDictionary<string, bool> access)
    {
        foreach (var id in EssentialIntakeIds(purpose))
        {
            if (!access.TryGetValue(id, out var ok) || !ok)
            {
                throw new InvalidOperationException(
                    $"Essential intake item '{id}' must be checked before confirming intake.");
            }
        }
    }

    internal static IReadOnlyList<string> EssentialIntakeIds(string purpose)
    {
        var core = new[]
        {
            "request-letter",
            "plc-form-01",
            "appendix-17",
            "tax-affidavit-2009-5",
            "nic-copy",
            "gn-certificate",
            "plan-sketch",
        };

        if (string.Equals(purpose, "Residential", StringComparison.OrdinalIgnoreCase))
        {
            return core.Concat(["reg-197-note", "circular-2008-04"]).ToArray();
        }

        if (string.Equals(purpose, "Agricultural", StringComparison.OrdinalIgnoreCase)
            || string.Equals(purpose, "Commercial", StringComparison.OrdinalIgnoreCase))
        {
            return core.Concat(["reg-198-note", "status-report", "appendix-18-19"]).ToArray();
        }

        return core;
    }
}