namespace StateLandGovernance.LeaseFileWorkspace.Application;

public interface ILeaseFileWorkspaceService
{
    Task<IReadOnlyList<LeaseFileSummaryDto>> SearchFilesAsync(
        LeaseFileSearchQueryDto query,
        CancellationToken cancellationToken = default);

    Task<LeaseFileDetailDto?> GetFileAsync(
        string fileId,
        CancellationToken cancellationToken = default);

    Task<LeaseFileDetailDto> CreateFileAsync(
        CreateLeaseFileDto create,
        CancellationToken cancellationToken = default);

    Task<LeaseFileAttachmentsDto> ListAttachmentsAsync(
        string fileId,
        CancellationToken cancellationToken = default);

    Task<ChecklistAttachmentMetaDto> UploadAttachmentAsync(
        string fileId,
        string checklistItemId,
        string actorId,
        string fileName,
        string contentType,
        ReadOnlyMemory<byte> content,
        CancellationToken cancellationToken = default);

    Task<(byte[] Content, string ContentType, string FileName)?> OpenAttachmentAsync(
        string fileId,
        Guid attachmentId,
        CancellationToken cancellationToken = default);

    Task DeleteAttachmentAsync(
        string fileId,
        Guid attachmentId,
        CancellationToken cancellationToken = default);

    Task<LeaseFileWorkflowDto> GetWorkflowAsync(
        string fileId,
        string actorId,
        CancellationToken cancellationToken = default);

    Task<LeaseFileWorkflowDto> UpsertWorkflowAsync(
        string fileId,
        string actorId,
        UpdateLeaseFileWorkflowDto update,
        CancellationToken cancellationToken = default);
}