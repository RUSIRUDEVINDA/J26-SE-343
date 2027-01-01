using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using StateLandGovernance.GovernanceIntelligence.Application.DTOs;
using StateLandGovernance.GovernanceIntelligence.Application.Interfaces;
using StateLandGovernance.GovernanceIntelligence.Domain.Enums;
using StateLandGovernance.GovernanceIntelligence.Infrastructure.Persistence;
using StateLandGovernance.GovernanceIntelligence.Infrastructure.Persistence.Entities;

namespace StateLandGovernance.GovernanceIntelligence.Infrastructure.Repositories;

/// <summary>
/// PostgreSQL implementation of IGovernanceAuditAnchorStore using Entity Framework Core.
/// Encapsulated inside Infrastructure layer.
/// </summary>
public sealed class PostgresGovernanceAuditAnchorStore : IGovernanceAuditAnchorStore
{
    private readonly GovernanceIntelligenceDbContext _dbContext;
    private readonly TimeProvider _timeProvider;
    private static readonly TimeSpan OutboxClaimLease = TimeSpan.FromMinutes(2);

    public PostgresGovernanceAuditAnchorStore(
        GovernanceIntelligenceDbContext dbContext,
        TimeProvider? timeProvider = null)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task SaveReceiptAsync(
        BlockchainAnchorReceipt receipt,
        AuditVerificationStatus? verificationStatus = null,
        string? failureReason = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(receipt);

        var now = _timeProvider.GetUtcNow().UtcDateTime;

        var existing = await _dbContext.GovernanceAuditAnchorReceipts
            .FirstOrDefaultAsync(x => x.AuditRecordId == receipt.AuditRecordId, cancellationToken);

        if (existing is null)
        {
            var entity = new GovernanceAuditAnchorReceiptEntity
            {
                Id = Guid.NewGuid(),
                AuditRecordId = receipt.AuditRecordId,
                RecordHash = receipt.RecordHash,
                AnchorStatus = (int)receipt.AnchorStatus,
                TransactionReference = receipt.TransactionReference,
                BlockNumber = receipt.BlockNumber,
                AnchoredAtUtc = receipt.AnchoredAtUtc,
                VerificationStatus = (int)(verificationStatus ?? (receipt.AnchorStatus == AnchorStatus.Anchored ? AuditVerificationStatus.Pending : AuditVerificationStatus.NotAnchored)),
                FailureReason = failureReason,
                RetryCount = 0,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };

            await _dbContext.GovernanceAuditAnchorReceipts.AddAsync(entity, cancellationToken);
        }
        else
        {
            existing.RecordHash = receipt.RecordHash;
            existing.AnchorStatus = (int)receipt.AnchorStatus;
            existing.TransactionReference = receipt.TransactionReference ?? existing.TransactionReference;
            existing.BlockNumber = receipt.BlockNumber ?? existing.BlockNumber;
            existing.AnchoredAtUtc = receipt.AnchoredAtUtc ?? existing.AnchoredAtUtc;
            if (verificationStatus.HasValue)
            {
                existing.VerificationStatus = (int)verificationStatus.Value;
                existing.LastVerifiedAtUtc = now;
            }
            if (failureReason != null)
            {
                existing.FailureReason = failureReason;
            }
            existing.UpdatedAtUtc = now;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<BlockchainAnchorReceipt?> GetReceiptByAuditRecordIdAsync(
        Guid auditRecordId,
        CancellationToken cancellationToken = default)
    {
        var entity = await _dbContext.GovernanceAuditAnchorReceipts
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.AuditRecordId == auditRecordId, cancellationToken);

        if (entity is null)
        {
            return null;
        }

        return new BlockchainAnchorReceipt(
            AuditRecordId: entity.AuditRecordId,
            RecordHash: entity.RecordHash,
            AnchorStatus: (AnchorStatus)entity.AnchorStatus,
            TransactionReference: entity.TransactionReference,
            BlockNumber: entity.BlockNumber,
            AnchoredAtUtc: entity.AnchoredAtUtc,
            VerificationStatus: (AuditVerificationStatus)entity.VerificationStatus,
            LastVerifiedAtUtc: entity.LastVerifiedAtUtc
        );
    }

    public async Task EnqueueOutboxAsync(
        Guid auditRecordId,
        string recordHash,
        EngineType engineType,
        string recordVersion = "AUDIT-V1",
        CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        // Idempotency check: if outbox entry already exists in pending/completed state, do not duplicate
        var existing = await _dbContext.GovernanceAuditAnchorOutbox
            .FirstOrDefaultAsync(x => x.AuditRecordId == auditRecordId && x.Status != 3, cancellationToken);

        if (existing != null)
        {
            return;
        }

        var outboxEntity = new GovernanceAuditAnchorOutboxEntity
        {
            Id = Guid.NewGuid(),
            AuditRecordId = auditRecordId,
            RecordHash = recordHash,
            EngineType = (int)engineType,
            RecordVersion = recordVersion,
            Status = 0, // Pending
            RetryCount = 0,
            NextAttemptAtUtc = now,
            CreatedAtUtc = now
        };

        await _dbContext.GovernanceAuditAnchorOutbox.AddAsync(outboxEntity, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Claims up to <paramref name="maxBatchSize"/> due outbox rows for this instance and returns only the rows it won.
    /// Each claim is one conditional UPDATE (status 0 or an expired lease, and due now) that moves the row to Processing and
    /// pushes NextAttemptAtUtc forward by the lease. PostgreSQL applies that UPDATE to a row only once, so two API
    /// instances can never both claim the same row. A worker that crashes mid-send leaves the row in Processing until the
    /// lease ends, then another worker may take it. The ledger contract accepts a repeated identical anchor, so a rare
    /// re-send after a lease expiry is harmless.
    /// </summary>
    public async Task<IReadOnlyList<AnchorOutboxItem>> GetPendingOutboxBatchAsync(
        int maxBatchSize,
        CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var leaseUntil = now.Add(OutboxClaimLease);

        var candidates = await _dbContext.GovernanceAuditAnchorOutbox
            .AsNoTracking()
            .Where(x => (x.Status == 0 || x.Status == 1) && x.NextAttemptAtUtc <= now)
            .OrderBy(x => x.CreatedAtUtc)
            .Take(maxBatchSize)
            .ToListAsync(cancellationToken);

        var claimed = new List<AnchorOutboxItem>(candidates.Count);
        foreach (var e in candidates)
        {
            var id = e.Id;
            var rows = await _dbContext.GovernanceAuditAnchorOutbox
                .Where(x => x.Id == id && (x.Status == 0 || x.Status == 1) && x.NextAttemptAtUtc <= now)
                .ExecuteUpdateAsync(set => set
                    .SetProperty(x => x.Status, 1)
                    .SetProperty(x => x.NextAttemptAtUtc, leaseUntil), cancellationToken);

            if (rows != 1)
            {
                continue; // another instance claimed it first
            }

            claimed.Add(new AnchorOutboxItem(
                Id: e.Id,
                AuditRecordId: e.AuditRecordId,
                RecordHash: e.RecordHash,
                EngineType: (EngineType)e.EngineType,
                RecordVersion: e.RecordVersion,
                RetryCount: e.RetryCount,
                NextAttemptAtUtc: leaseUntil));
        }

        return claimed;
    }

    public async Task MarkOutboxCompletedAsync(
        Guid outboxId,
        CancellationToken cancellationToken = default)
    {
        var entity = await _dbContext.GovernanceAuditAnchorOutbox
            .FirstOrDefaultAsync(x => x.Id == outboxId, cancellationToken);

        if (entity != null)
        {
            entity.Status = 2; // Completed
            entity.ProcessedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task RecordOutboxFailureAsync(
        Guid outboxId,
        string errorMessage,
        int retryDelaySeconds,
        CancellationToken cancellationToken = default)
    {
        var entity = await _dbContext.GovernanceAuditAnchorOutbox
            .FirstOrDefaultAsync(x => x.Id == outboxId, cancellationToken);

        if (entity != null)
        {
            entity.RetryCount++;
            entity.LastErrorMessage = errorMessage.Length > 1000 ? errorMessage[..1000] : errorMessage;
            var now = _timeProvider.GetUtcNow().UtcDateTime;

            if (entity.RetryCount >= 10)
            {
                entity.Status = 3; // DeadLetter
            }
            else
            {
                entity.Status = 0; // Return to pending
                entity.NextAttemptAtUtc = now.AddSeconds(retryDelaySeconds);
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
        }
    }
}
