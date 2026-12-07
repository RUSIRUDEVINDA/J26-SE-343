namespace StateLandGovernance.LeaseFileWorkspace.Application;

public interface ILeaseFileWorkspaceService
{
    Task<IReadOnlyList<LeaseFileSummaryDto>> SearchFilesAsync(
        LeaseFileSearchQueryDto query,
        CancellationToken cancellationToken = default);

    Task<LeaseFileDetailDto?> GetFileAsync(
        string fileId,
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