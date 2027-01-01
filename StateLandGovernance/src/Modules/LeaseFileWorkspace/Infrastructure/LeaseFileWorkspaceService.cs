using Microsoft.EntityFrameworkCore;
using StateLandGovernance.LeaseFileWorkspace.Application;
using StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence;
using StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence.Entities;

namespace StateLandGovernance.LeaseFileWorkspace.Infrastructure;

public sealed class LeaseFileWorkspaceService : ILeaseFileWorkspaceService
{
    public const int MaxAttachmentBytes = 15 * 1024 * 1024;

    private static readonly HashSet<string> AllowedPurposes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Residential",
        "Commercial",
        "Agricultural",
        "Other",
    };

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

    public async Task<LeaseFileDetailDto> CreateFileAsync(
        CreateLeaseFileDto create,
        CancellationToken cancellationToken = default)
    {
        ValidateCreate(create);

        var id = string.IsNullOrWhiteSpace(create.Id)
            ? await AllocateFileIdAsync(cancellationToken)
            : create.Id.Trim();

        if (await _db.LeaseFiles.AnyAsync(f => f.Id == id, cancellationToken))
        {
            throw new InvalidOperationException($"Lease file '{id}' already exists.");
        }

        var entity = new LeaseFileEntity
        {
            Id = id,
            Name = create.Name.Trim(),
            LeadFileNo = create.LeadFileNo.Trim(),
            District = create.District.Trim(),
            DivisionalSecretariat = create.DivisionalSecretariat.Trim(),
            GnDivision = create.GnDivision.Trim(),
            IdNo = create.IdNo.Trim(),
            DsFileNo = create.DsFileNo.Trim(),
            DsFileYear = create.DsFileYear.Trim(),
            ProvFileNo = create.ProvFileNo.Trim(),
            ProvFileYear = create.ProvFileYear.Trim(),
            LeadFileNoDetail = create.LeadFileNoDetail.Trim(),
            LeadFileYear = create.LeadFileYear.Trim(),
            Purpose = NormalizePurpose(create.Purpose),
            ProcedureStage = "dsIntake",
            RequiresMinisterApproval = create.RequiresMinisterApproval,
            KachcharyQualified = create.KachcharyQualified,
            DefaultIntakeCheckedIdsJson = LeaseFileWorkspaceJson.WriteStringList([]),
        };

        _db.LeaseFiles.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);

        return MapDetail(entity);
    }

    public async Task<LeaseFileAttachmentsDto> ListAttachmentsAsync(
        string fileId,
        CancellationToken cancellationToken = default)
    {
        await EnsureFileExistsAsync(fileId, cancellationToken);
        var map = await LoadAttachmentMapAsync(fileId, cancellationToken);
        return new LeaseFileAttachmentsDto(map);
    }

    public async Task<ChecklistAttachmentMetaDto> UploadAttachmentAsync(
        string fileId,
        string checklistItemId,
        string actorId,
        string fileName,
        string contentType,
        ReadOnlyMemory<byte> content,
        CancellationToken cancellationToken = default)
    {
        await EnsureFileExistsAsync(fileId, cancellationToken);

        var itemId = checklistItemId.Trim();
        if (string.IsNullOrWhiteSpace(itemId))
        {
            throw new InvalidOperationException("Checklist item id is required.");
        }

        if (content.Length is <= 0 or > MaxAttachmentBytes)
        {
            throw new InvalidOperationException(
                $"Attachment must be between 1 byte and {MaxAttachmentBytes} bytes.");
        }

        var safeName = Path.GetFileName(fileName.Trim());
        if (string.IsNullOrWhiteSpace(safeName))
        {
            throw new InvalidOperationException("File name is required.");
        }

        var entity = new LeaseFileChecklistAttachmentEntity
        {
            Id = Guid.NewGuid(),
            LeaseFileId = fileId,
            ChecklistItemId = itemId,
            FileName = safeName,
            ContentType = string.IsNullOrWhiteSpace(contentType)
                ? "application/octet-stream"
                : contentType.Trim(),
            SizeBytes = content.Length,
            Content = content.ToArray(),
            UploadedByActorId = actorId,
            UploadedUtc = DateTimeOffset.UtcNow,
        };

        _db.ChecklistAttachments.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);

        return MapAttachmentMeta(entity);
    }

    public async Task<(byte[] Content, string ContentType, string FileName)?> OpenAttachmentAsync(
        string fileId,
        Guid attachmentId,
        CancellationToken cancellationToken = default)
    {
        var row = await _db.ChecklistAttachments
            .AsNoTracking()
            .FirstOrDefaultAsync(
                a => a.Id == attachmentId && a.LeaseFileId == fileId,
                cancellationToken);

        return row is null ? null : (row.Content, row.ContentType, row.FileName);
    }

    public async Task DeleteAttachmentAsync(
        string fileId,
        Guid attachmentId,
        CancellationToken cancellationToken = default)
    {
        var row = await _db.ChecklistAttachments
            .FirstOrDefaultAsync(
                a => a.Id == attachmentId && a.LeaseFileId == fileId,
                cancellationToken);

        if (row is null)
        {
            throw new KeyNotFoundException("Attachment was not found.");
        }

        _db.ChecklistAttachments.Remove(row);
        await _db.SaveChangesAsync(cancellationToken);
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

        var attachments = await LoadAttachmentMapAsync(fileId, cancellationToken);

        if (session is null)
        {
            return BuildDefaultWorkflow(file, actorId, attachments);
        }

        return MapWorkflow(session, attachments);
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

        var attachments = await LoadAttachmentMapAsync(fileId, cancellationToken);
        return MapWorkflow(session, attachments);
    }

    private async Task EnsureFileExistsAsync(string fileId, CancellationToken cancellationToken)
    {
        if (!await _db.LeaseFiles.AnyAsync(f => f.Id == fileId, cancellationToken))
        {
            throw new KeyNotFoundException($"Lease file '{fileId}' was not found.");
        }
    }

    private async Task<string> AllocateFileIdAsync(CancellationToken cancellationToken)
    {
        var year = DateTime.UtcNow.Year;
        var prefix = $"LF-{year}-";
        var ids = await _db.LeaseFiles
            .AsNoTracking()
            .Where(f => f.Id.StartsWith(prefix))
            .Select(f => f.Id)
            .ToListAsync(cancellationToken);

        var max = 0;
        foreach (var id in ids)
        {
            var suffix = id[prefix.Length..];
            if (int.TryParse(suffix, out var sequence) && sequence > max)
            {
                max = sequence;
            }
        }

        return $"{prefix}{max + 1:D4}";
    }

    private static void ValidateCreate(CreateLeaseFileDto create)
    {
        if (string.IsNullOrWhiteSpace(create.Name))
        {
            throw new InvalidOperationException("Applicant or entity name is required.");
        }

        if (!AllowedPurposes.Contains(create.Purpose))
        {
            throw new InvalidOperationException("Purpose must be Residential, Commercial, Agricultural, or Other.");
        }

        static void Require(string? value, string field)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new InvalidOperationException($"{field} is required.");
            }
        }

        Require(create.LeadFileNo, "Lead file number");
        Require(create.District, "District");
        Require(create.DivisionalSecretariat, "Divisional Secretariat");
        Require(create.GnDivision, "GN division");
        Require(create.IdNo, "NIC or registration number");
        Require(create.DsFileNo, "DS file number");
        Require(create.DsFileYear, "DS file year");
        Require(create.ProvFileNo, "Provincial file number");
        Require(create.ProvFileYear, "Provincial file year");
        Require(create.LeadFileNoDetail, "Lead file detail");
        Require(create.LeadFileYear, "Lead file year");
    }

    private static string NormalizePurpose(string purpose) =>
        AllowedPurposes.First(p => string.Equals(p, purpose, StringComparison.OrdinalIgnoreCase));

    private async Task<IReadOnlyDictionary<string, IReadOnlyList<ChecklistAttachmentMetaDto>>>
        LoadAttachmentMapAsync(string fileId, CancellationToken cancellationToken)
    {
        var rows = await _db.ChecklistAttachments
            .AsNoTracking()
            .Where(a => a.LeaseFileId == fileId)
            .OrderBy(a => a.UploadedUtc)
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(r => r.ChecklistItemId, StringComparer.Ordinal)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<ChecklistAttachmentMetaDto>)g
                    .Select(MapAttachmentMeta)
                    .ToList(),
                StringComparer.Ordinal);
    }

    private static ChecklistAttachmentMetaDto MapAttachmentMeta(
        LeaseFileChecklistAttachmentEntity entity) =>
        new(
            entity.Id,
            entity.FileName,
            entity.ContentType,
            entity.SizeBytes,
            entity.UploadedUtc);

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
        string actorId,
        IReadOnlyDictionary<string, IReadOnlyList<ChecklistAttachmentMetaDto>> attachments) =>
        new(
            file.Id,
            actorId,
            SeedAccessFromFile(file),
            new Dictionary<string, bool>(),
            "",
            false,
            false,
            null,
            attachments,
            DateTimeOffset.UtcNow);

    private static LeaseFileWorkflowDto MapWorkflow(
        LeaseFileWorkflowSessionEntity session,
        IReadOnlyDictionary<string, IReadOnlyList<ChecklistAttachmentMetaDto>> attachments) =>
        new(
            session.LeaseFileId,
            session.ActorId,
            LeaseFileWorkspaceJson.ReadBoolMap(session.AccessCheckedJson),
            LeaseFileWorkspaceJson.ReadBoolMap(session.IncludeCheckedJson),
            session.DsRecommendation,
            session.IntakeStepDone,
            session.ClearanceStepDone,
            session.PurposeOverride,
            attachments,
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