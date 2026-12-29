using System;
using System.Threading;
using System.Threading.Tasks;

namespace StateLandGovernance.LeaseFeasibility.Application.Interfaces;

/// <summary>
/// Saves the Component 2 review flow (reviewed fields, assessment and proposal draft) so it survives a reload.
/// The workspace ID is an unguessable value held by the browser; it is not a login or an ownership check.
/// </summary>
public interface IFinancialWorkspaceStore
{
    Task<string?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Creates the workspace or replaces its previous state.</summary>
    Task SaveAsync(Guid id, string stateJson, DateTimeOffset savedAt, CancellationToken cancellationToken = default);
}
