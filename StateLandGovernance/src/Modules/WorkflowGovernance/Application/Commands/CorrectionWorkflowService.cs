namespace StateLandGovernance.WorkflowGovernance.Application.Commands;

using StateLandGovernance.WorkflowGovernance.Application.DTOs;
using StateLandGovernance.WorkflowGovernance.Application.Interfaces;
using StateLandGovernance.WorkflowGovernance.Domain.DocumentCompleteness;
using StateLandGovernance.WorkflowGovernance.Domain.Documents;
using StateLandGovernance.WorkflowGovernance.Domain.LeaseCases;

/// <summary>Administrative intake and review only. Completeness is always reassessed separately.</summary>
public sealed class CorrectionWorkflowService(ICorrectionRepository corrections, ILeaseCaseRepository cases,
    IGovernedDocumentRepository documents, IWorkflowGovernanceUnitOfWork unitOfWork, TimeProvider clock,
    ICorrectionSubmissionTransaction transaction)
{
    public Task<CorrectionRecord> RegisterAndSubmitAsync(Guid caseId, Guid requestId, Guid actor,
        Func<Task<GovernedDocumentDto>> registerDocument, string? notes, int expectedRevision, CancellationToken ct)
        => transaction.ExecuteAsync(async () =>
        {
            var document = await registerDocument();
            return await SubmitAsync(caseId, requestId, actor, document.Id, document.ActiveVersionId, notes, expectedRevision, ct);
        }, ct);

    public async Task<CorrectionRecord> CreateAsync(Guid caseId, Guid officer, string action,
        string classification, string? sectionId, string? friendlyItemName, string? issue, string instructions, DateTime dueDate,
        CancellationToken cancellationToken)
    {
        if (action is not ("UploadSupportingDocument" or "ReviseProposal") || string.IsNullOrWhiteSpace(instructions))
            throw new ArgumentException("A supported correction action and officer instructions are required.");
        if (dueDate.Kind != DateTimeKind.Utc) throw new ArgumentException("The due date must be UTC.");
        if (action == "ReviseProposal") classification = "Proposal";
        var leaseCase = await cases.GetByIdAsync(new LeaseCaseId(caseId), cancellationToken)
            ?? throw new ArgumentException("Case not found.");
        var requirement = leaseCase.AddDocumentSubmissionRequirement(new DocumentClassificationCode(classification), dueDate);
        var record = new CorrectionRecord { Id = requirement.Id, LeaseCaseId = caseId, RequestedBy = officer,
            CreatedAtUtc = clock.GetUtcNow().UtcDateTime, DueDateUtc = dueDate, RequiredAction = action,
            ClassificationCode = classification, SectionId = sectionId, FriendlyItemName = friendlyItemName,
            Issue = issue, Instructions = instructions };
        await corrections.SaveAsync(record, cancellationToken);
        await unitOfWork.CommitAsync(cancellationToken);
        return record;
    }

    /// <summary>Creates a single officer-dispatched batch while retaining an auditable requirement per requested item.</summary>
    public async Task<IReadOnlyList<CorrectionRecord>> CreateBatchAsync(Guid caseId, Guid officer,
        IReadOnlyList<(string SectionId, string FriendlyItemName, string Issue, string? OriginalValue, string Instructions)> items,
        DateTime dueDate, CancellationToken cancellationToken)
    {
        if (items.Count == 0 || items.Any(item => string.IsNullOrWhiteSpace(item.SectionId) || string.IsNullOrWhiteSpace(item.Instructions)))
            throw new ArgumentException("Each correction item must identify a proposal section and instructions.");
        if (dueDate.Kind != DateTimeKind.Utc) throw new ArgumentException("The due date must be UTC.");
        var leaseCase = await cases.GetByIdAsync(new LeaseCaseId(caseId), cancellationToken) ?? throw new ArgumentException("Case not found.");
        var now = clock.GetUtcNow().UtcDateTime;
        var records = new List<CorrectionRecord>();
        foreach (var item in items.DistinctBy(item => item.SectionId, StringComparer.OrdinalIgnoreCase))
        {
            var requirement = leaseCase.AddDocumentSubmissionRequirement(new DocumentClassificationCode("Proposal"), dueDate);
            var record = new CorrectionRecord { Id = requirement.Id, LeaseCaseId = caseId, RequestedBy = officer,
                CreatedAtUtc = now, DueDateUtc = dueDate, RequiredAction = "ReviseProposal", ClassificationCode = "Proposal",
                SectionId = item.SectionId, FriendlyItemName = item.FriendlyItemName, Issue = item.Issue,
                OriginalValue = item.OriginalValue,
                Instructions = item.Instructions };
            await corrections.SaveAsync(record, cancellationToken);
            records.Add(record);
        }
        await unitOfWork.CommitAsync(cancellationToken);
        return records;
    }

    public async Task<CorrectionRecord> SubmitAsync(Guid caseId, Guid requestId, Guid actor,
        Guid documentId, Guid versionId, string? notes, int expectedRevision, CancellationToken cancellationToken)
    {
        var record = await GetSubmittableAsync(caseId, requestId, expectedRevision, cancellationToken);
        var leaseCase = await cases.GetByIdAsync(new LeaseCaseId(caseId), cancellationToken)
            ?? throw new ArgumentException("Case not found.");
        if (leaseCase.CreatedByActorId != actor) throw new UnauthorizedAccessException("Only the applicant can submit a correction.");
        var document = await documents.GetByIdAsync(new GovernedDocumentId(documentId), cancellationToken)
            ?? throw new ArgumentException("Document not found.");
        if (document.LeaseCaseId.Value != caseId || document.ActiveVersionId.Value != versionId)
            throw new ArgumentException("Correction must reference a current document version belonging to this case.");
        if (!string.Equals(document.LogicalCategory, record.ClassificationCode, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The document category does not match the correction request.");
        record.Submissions.Add(new(documentId, versionId, actor, clock.GetUtcNow().UtcDateTime, notes,
            document.Versions.Single(v => v.Id.Value == versionId).OriginalFileName));
        record.Status = "SubmittedAwaitingReview";
        record.Revision++;
        await corrections.SaveAsync(record, cancellationToken);
        await unitOfWork.CommitAsync(cancellationToken);
        return record;
    }

    public async Task<CorrectionRecord> SubmitTextAsync(Guid caseId, Guid requestId, Guid actor,
        string responseText, int expectedRevision, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(responseText))
            throw new ArgumentException("Please provide a written response, an attachment, or both.");
        var record = await GetSubmittableAsync(caseId, requestId, expectedRevision, cancellationToken);
        await EnsureApplicantOwnsCaseAsync(caseId, actor, cancellationToken);
        record.Submissions.Add(new(Guid.Empty, Guid.Empty, actor, clock.GetUtcNow().UtcDateTime,
            responseText.Trim()));
        record.Status = "SubmittedAwaitingReview";
        record.Revision++;
        await corrections.SaveAsync(record, cancellationToken);
        await unitOfWork.CommitAsync(cancellationToken);
        return record;
    }

    /// <summary>Links one revised proposal version to every correction in an officer-dispatched batch.</summary>
    public Task<IReadOnlyList<CorrectionRecord>> RegisterAndSubmitBatchAsync(Guid caseId,
        IReadOnlyList<(Guid RequestId, int ExpectedRevision)> requests, Guid actor,
        Func<Task<GovernedDocumentDto>> registerRevision, string? notes, CancellationToken ct)
        => transaction.ExecuteAsync(async () =>
        {
            var document = await registerRevision();
            return await SubmitBatchAsync(caseId, requests, actor, document.Id, document.ActiveVersionId, notes, ct);
        }, ct);

    private async Task<IReadOnlyList<CorrectionRecord>> SubmitBatchAsync(Guid caseId,
        IReadOnlyList<(Guid RequestId, int ExpectedRevision)> requests, Guid actor, Guid documentId,
        Guid versionId, string? notes, CancellationToken ct)
    {
        if (requests.Count == 0) throw new ArgumentException("At least one correction request is required.");
        var leaseCase = await cases.GetByIdAsync(new LeaseCaseId(caseId), ct) ?? throw new ArgumentException("Case not found.");
        if (leaseCase.CreatedByActorId != actor) throw new UnauthorizedAccessException("Only the applicant can submit a correction.");
        var document = await documents.GetByIdAsync(new GovernedDocumentId(documentId), ct) ?? throw new ArgumentException("Document not found.");
        if (document.LeaseCaseId.Value != caseId || document.ActiveVersionId.Value != versionId || !string.Equals(document.LogicalCategory, "Proposal", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("A batch proposal correction must reference the current Proposal version for this case.");
        var records = new List<CorrectionRecord>();
        foreach (var request in requests.DistinctBy(x => x.RequestId))
        {
            var record = await GetSubmittableAsync(caseId, request.RequestId, request.ExpectedRevision, ct);
            if (!string.Equals(record.RequiredAction, "ReviseProposal", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Only proposal revision requests can be submitted as one batch.");
            record.Submissions.Add(new(documentId, versionId, actor, clock.GetUtcNow().UtcDateTime, notes,
                document.Versions.Single(v => v.Id.Value == versionId).OriginalFileName));
            record.Status = "SubmittedAwaitingReview";
            record.Revision++;
            await corrections.SaveAsync(record, ct);
            records.Add(record);
        }
        await unitOfWork.CommitAsync(ct);
        return records;
    }

    public async Task<IReadOnlyList<CorrectionRecord>> SubmitTextBatchAsync(Guid caseId,
        IReadOnlyList<(Guid RequestId, int ExpectedRevision)> requests, Guid actor, string responseText,
        CancellationToken cancellationToken)
    {
        if (requests.Count == 0) throw new ArgumentException("At least one correction request is required.");
        if (string.IsNullOrWhiteSpace(responseText))
            throw new ArgumentException("Please provide a written response, an attachment, or both.");
        await EnsureApplicantOwnsCaseAsync(caseId, actor, cancellationToken);
        var records = new List<CorrectionRecord>();
        foreach (var request in requests.DistinctBy(x => x.RequestId))
        {
            var record = await GetSubmittableAsync(caseId, request.RequestId, request.ExpectedRevision, cancellationToken);
            record.Submissions.Add(new(Guid.Empty, Guid.Empty, actor, clock.GetUtcNow().UtcDateTime,
                responseText.Trim()));
            record.Status = "SubmittedAwaitingReview";
            record.Revision++;
            await corrections.SaveAsync(record, cancellationToken);
            records.Add(record);
        }
        await unitOfWork.CommitAsync(cancellationToken);
        return records;
    }

    public async Task<CorrectionRecord> ReviewAsync(Guid caseId, Guid requestId, Guid officer,
        bool accept, string reason, int expectedRevision, CancellationToken cancellationToken)
    {
        var record = await GetPendingAsync(caseId, requestId, expectedRevision, cancellationToken);
        if (record.Status != "SubmittedAwaitingReview" || (!accept && string.IsNullOrWhiteSpace(reason)))
            throw new ArgumentException("An awaiting submission is required, and rejection requires a reason.");
        var submission = record.Submissions.Last();
        if (submission.DocumentId != Guid.Empty)
        {
            var document = await documents.GetByIdAsync(new GovernedDocumentId(submission.DocumentId), cancellationToken);
            if (document is null || document.LeaseCaseId.Value != caseId || document.ActiveVersionId.Value != submission.VersionId)
                throw new InvalidOperationException("The submitted version is stale. Submit the current version for review.");
        }
        var now = clock.GetUtcNow().UtcDateTime;
        if (accept && submission.DocumentId != Guid.Empty)
        {
            var leaseCase = await cases.GetByIdAsync(new LeaseCaseId(caseId), cancellationToken)
                ?? throw new ArgumentException("Case not found.");
            leaseCase.FulfillDocumentRequirement(requestId, new GovernedDocumentId(submission.DocumentId), now);
        }
        record.Submissions[^1] = submission with { ReviewedBy = officer, ReviewedAtUtc = now,
            Decision = accept ? "Accepted" : "Rejected", ReviewReason = reason };
        record.Status = accept ? "AcceptedAwaitingReassessment" : "ChangesRequested";
        record.Revision++;
        await corrections.SaveAsync(record, cancellationToken);
        await unitOfWork.CommitAsync(cancellationToken);
        return record;
    }

    private async Task<CorrectionRecord> GetPendingAsync(Guid caseId, Guid requestId, int revision, CancellationToken ct)
    {
        var record = await corrections.GetAsync(caseId, requestId, ct) ?? throw new ArgumentException("Correction not found.");
        if (record.Purpose != "Correction") throw new ArgumentException("This record requires the governed fulfillment API.");
        if (record.Revision != revision) throw new InvalidOperationException("Correction revision conflict. Reload before retrying.");
        if (record.Status == "AcceptedAwaitingReassessment") throw new InvalidOperationException("Correction is already reviewed.");
        return record;
    }

    private async Task<CorrectionRecord> GetSubmittableAsync(Guid caseId, Guid requestId, int revision, CancellationToken ct)
    {
        var record = await GetPendingAsync(caseId, requestId, revision, ct);
        if (record.Status is not ("Pending" or "ChangesRequested"))
            throw new InvalidOperationException("This correction is already awaiting officer review. Reload before retrying.");
        return record;
    }

    private async Task EnsureApplicantOwnsCaseAsync(Guid caseId, Guid actor, CancellationToken ct)
    {
        var leaseCase = await cases.GetByIdAsync(new LeaseCaseId(caseId), ct)
            ?? throw new ArgumentException("Case not found.");
        if (leaseCase.CreatedByActorId != actor)
            throw new UnauthorizedAccessException("Only the applicant can submit a correction.");
    }
}
