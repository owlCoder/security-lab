using Platform.Identity.Enums.Audit;
using Platform.Identity.Models.Accounts;
using Platform.Identity.Models.Audit;

namespace Platform.Identity.Interfaces.Audit;

/// <summary>Claim/acknowledge durable facts; false means the lease is no longer owned.</summary>
public interface ILockoutAuditOutboxStore
{
    Task<AccountOperationResult<IReadOnlyList<PendingLockoutAudit>>> ClaimDueAsync(
        int batchSize, DateTimeOffset now, TimeSpan lease, CancellationToken ct = default);
    Task<AccountOperationResult<bool>> AcknowledgeAsync(
        Guid eventId, Guid claimToken, DateTimeOffset now, CancellationToken ct = default);
    Task<AccountOperationResult<bool>> ScheduleRetryAsync(Guid eventId, Guid claimToken,
        DateTimeOffset now, DateTimeOffset retryAt, LockoutAuditFailure failure, CancellationToken ct = default);
    Task<AccountOperationResult<bool>> ParkAsync(Guid eventId, Guid claimToken,
        DateTimeOffset now, LockoutAuditFailure failure, CancellationToken ct = default);
}
