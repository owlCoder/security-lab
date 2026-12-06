using Microsoft.Extensions.Logging;
using Platform.Audit.Contracts;
using Platform.Identity.Enums.Audit;
using Platform.Identity.Helpers.Accounts;
using Platform.Identity.Interfaces.Audit;
using Platform.Identity.Models.Accounts;
using Platform.Identity.Models.Audit;

namespace Platform.Identity.Services.Audit;

/// <summary>At-least-once delivery of saved transition facts, independent of the originating HTTP request.</summary>
public sealed class LockoutAuditDispatcher(ILockoutAuditOutboxStore store, ITrustedAuditWriter writer,
    TimeProvider clock, ILogger<LockoutAuditDispatcher> logger)
{
    public Task<AccountOperationResult<int>> DispatchAsync(CancellationToken ct = default) =>
        AccountOperation.RunAsync(() => DispatchCoreAsync(ct), ct);

    private async Task<int> DispatchCoreAsync(CancellationToken ct)
    {
        var claimed = await store.ClaimDueAsync(10, clock.GetUtcNow(), TimeSpan.FromMinutes(2), ct);
        if (claimed is not AccountOperationResult<IReadOnlyList<PendingLockoutAudit>>.Success batch)
        {
            if (!ct.IsCancellationRequested)
                logger.LogError("Lockout audit claim unavailable; durable records remain pending.");
            return 0;
        }
        var delivered = 0;
        foreach (var row in batch.Value)
        {
            if (ct.IsCancellationRequested)
                break;
            var mapped = AccountLockoutAuditMapper.Create(row.EventId, row.AccountId, row.CorrelationId,
                row.LockoutStartedAt, row.LockoutEnd);
            if (row.ServiceActorId != IdentityAuditPrincipal.ServiceActorId ||
                mapped is not AuditMappingResult<AccountLockoutAuditMessage>.Success message)
            {
                await ParkAsync(row, LockoutAuditFailure.InvalidSavedFacts, ct);
                continue;
            }

            // Cooperative per-write deadline. The scope stays alive until the provider finishes.
            // The worker never starts another batch while this one is still running.
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(10));
            var written = await AccountOperation.RunAsync(async () =>
                await writer.WriteAsync(message.Value.Draft, message.Value.Context, deadline.Token), deadline.Token);
            if (ct.IsCancellationRequested)
                break; // A completed write without ack is safely replayed with the same EventId after the lease.
            if (written is AccountOperationResult<AuditWriteResult>.Success { Value.IsRecorded: true } recorded)
            {
                if (recorded.Value.EventId != row.EventId)
                {
                    await ParkAsync(row, LockoutAuditFailure.Rejected, ct);
                    continue;
                }
                var ack = await store.AcknowledgeAsync(row.EventId, row.ClaimToken, clock.GetUtcNow(), ct);
                if (ack is AccountOperationResult<bool>.Success { Value: true })
                    delivered++;
                else
                    logger.LogWarning("Lockout audit acknowledgement not confirmed. EventId={EventId}; replay is safe.", row.EventId);
                continue;
            }
            if (written is AccountOperationResult<AuditWriteResult>.Success { Value.Status: AuditWriteStatus.Rejected } rejected)
            {
                await ParkAsync(row, rejected.Value.RejectionCode == AuditRejectionCode.EventIdConflict
                    ? LockoutAuditFailure.EventIdConflict : LockoutAuditFailure.Rejected, ct);
                continue;
            }
            var now = clock.GetUtcNow();
            var retryAt = now.AddSeconds(Math.Min(300, Math.Pow(2, Math.Clamp(row.Attempt, 1, 9))));
            var retry = await store.ScheduleRetryAsync(row.EventId, row.ClaimToken, now, retryAt,
                LockoutAuditFailure.Unavailable, ct);
            logger.LogError("Lockout audit unavailable. EventId={EventId}; retry persisted={Persisted}.", row.EventId,
                retry is AccountOperationResult<bool>.Success { Value: true });
        }
        return delivered;
    }

    private async Task ParkAsync(PendingLockoutAudit row, LockoutAuditFailure failure, CancellationToken ct)
    {
        var parked = await store.ParkAsync(row.EventId, row.ClaimToken, clock.GetUtcNow(), failure, ct);
        logger.LogError("Lockout audit requires investigation. EventId={EventId} Code={Code} Parked={Parked}.",
            row.EventId, failure, parked is AccountOperationResult<bool>.Success { Value: true });
    }
}
