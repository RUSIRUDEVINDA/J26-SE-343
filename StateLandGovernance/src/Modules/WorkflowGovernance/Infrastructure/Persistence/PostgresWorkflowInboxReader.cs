namespace StateLandGovernance.WorkflowGovernance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using StateLandGovernance.WorkflowGovernance.Application.Interfaces;
using StateLandGovernance.WorkflowGovernance.Domain.WorkflowExecution;
using StateLandGovernance.WorkflowGovernance.Infrastructure.Persistence.Mappings;

/// <summary>Read-only. Lists executions across cases for the institution inbox; writes nothing.</summary>
public sealed class PostgresWorkflowInboxReader(WorkflowGovernanceDbContext db) : IWorkflowInboxReader
{
    public async Task<IReadOnlyList<InboxExecutionRow>> ListAsync(CancellationToken ct)
    {
        var executions = await db.WorkflowExecutions.AsNoTracking().ToListAsync(ct);
        var cases = await db.LeaseCases.AsNoTracking()
            .Select(c => new { c.Id, c.ApplicationReference, c.CurrentVerifiedFactSnapshotId }).ToListAsync(ct);
        var byId = cases.ToDictionary(c => c.Id);
        var rows = new List<InboxExecutionRow>();
        foreach (var entity in executions)
        {
            if (!byId.TryGetValue(entity.LeaseCaseId, out var leaseCase)) continue;
            using var json = JsonDocument.Parse(entity.RuleSetReferenceJson);
            // A legacy row without the full committed state cannot be shown; the case page reports it.
            if (!json.RootElement.TryGetProperty("execution", out var state)) continue;
            var execution = PersistenceJsonSerializer.Deserialize<WorkflowExecution>(state.GetRawText());
            if (execution is null) continue;
            rows.Add(new(entity.LeaseCaseId, leaseCase.ApplicationReference, leaseCase.CurrentVerifiedFactSnapshotId, execution));
        }
        return rows;
    }
}

/// <summary>Default when durable storage is not configured: an empty inbox, never an error.</summary>
public sealed class UnavailableWorkflowInboxReader : IWorkflowInboxReader
{
    public Task<IReadOnlyList<InboxExecutionRow>> ListAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<InboxExecutionRow>>(Array.Empty<InboxExecutionRow>());
}
