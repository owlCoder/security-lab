using Microsoft.EntityFrameworkCore;
using Platform.Identity.Enums.Audit;
using Platform.Identity.Helpers.Accounts;
using Platform.Identity.Interfaces.Audit;
using Platform.Identity.Models.Accounts;
using Platform.Identity.Models.Audit;

namespace Platform.Identity.Persistence.Audit;

internal sealed class EfLockoutAuditOutboxStore(PlatformIdentityDbContext db) : ILockoutAuditOutboxStore
{
    public Task<AccountOperationResult<IReadOnlyList<PendingLockoutAudit>>> ClaimDueAsync(
        int batchSize, DateTimeOffset now, TimeSpan lease, CancellationToken ct = default) =>
        AccountOperation.RunAsync<IReadOnlyList<PendingLockoutAudit>>(async () =>
        {
            if (batchSize is < 1 or > 100 || lease <= TimeSpan.Zero || lease > TimeSpan.FromMinutes(5))
                return Array.Empty<PendingLockoutAudit>();
            var token = Guid.NewGuid();
            var until = now + lease;
            return await db.Database.SqlQuery<PendingLockoutAudit>($"""
                WITH claimed AS (
                    UPDATE identity.lockout_audit_deliveries AS d
                    SET claim_token = {token}, claimed_until = {until}, attempts = attempts + 1
                    WHERE d.event_id IN (
                        SELECT event_id FROM identity.lockout_audit_deliveries
                        WHERE acknowledged_at IS NULL AND parked_at IS NULL AND next_attempt_at <= {now}
                          AND (claimed_until IS NULL OR claimed_until <= {now})
                        ORDER BY next_attempt_at, event_id LIMIT {batchSize} FOR UPDATE SKIP LOCKED)
                    RETURNING d.event_id, d.attempts, d.claim_token
                )
                SELECT f.event_id AS "EventId", f.account_id AS "AccountId", f.service_actor_id AS "ServiceActorId",
                    f.correlation_id AS "CorrelationId", f.lockout_started_at AS "LockoutStartedAt",
                    f.lockout_end AS "LockoutEnd", c.attempts AS "Attempt", c.claim_token AS "ClaimToken"
                FROM claimed c JOIN identity.lockout_audit_outbox f USING (event_id)
                """).ToListAsync(ct);
        }, ct);

    public Task<AccountOperationResult<bool>> AcknowledgeAsync(Guid eventId, Guid claimToken,
        DateTimeOffset now, CancellationToken ct = default) => AccountOperation.RunAsync(async () =>
        await Owned(eventId, claimToken, now).ExecuteUpdateAsync(set => set
            .SetProperty(x => x.AcknowledgedAt, now).SetProperty(x => x.ClaimToken, (Guid?)null)
            .SetProperty(x => x.ClaimedUntil, (DateTimeOffset?)null).SetProperty(x => x.LastFailure, (string?)null), ct) == 1, ct);

    public Task<AccountOperationResult<bool>> ScheduleRetryAsync(Guid eventId, Guid claimToken,
        DateTimeOffset now, DateTimeOffset retryAt, LockoutAuditFailure failure, CancellationToken ct = default) =>
        AccountOperation.RunAsync(async () => await Owned(eventId, claimToken, now).ExecuteUpdateAsync(set => set
            .SetProperty(x => x.NextAttemptAt, retryAt).SetProperty(x => x.LastFailure, Code(failure))
            .SetProperty(x => x.ClaimToken, (Guid?)null).SetProperty(x => x.ClaimedUntil, (DateTimeOffset?)null), ct) == 1, ct);

    public Task<AccountOperationResult<bool>> ParkAsync(Guid eventId, Guid claimToken,
        DateTimeOffset now, LockoutAuditFailure failure, CancellationToken ct = default) =>
        AccountOperation.RunAsync(async () => await Owned(eventId, claimToken, now).ExecuteUpdateAsync(set => set
            .SetProperty(x => x.ParkedAt, now).SetProperty(x => x.LastFailure, Code(failure))
            .SetProperty(x => x.ClaimToken, (Guid?)null).SetProperty(x => x.ClaimedUntil, (DateTimeOffset?)null), ct) == 1, ct);

    private IQueryable<Entities.LockoutAuditDelivery> Owned(Guid id, Guid token, DateTimeOffset now) =>
        db.LockoutAuditDeliveries.Where(x => x.EventId == id && x.ClaimToken == token && x.ClaimedUntil > now
            && x.AcknowledgedAt == null && x.ParkedAt == null);

    private static string Code(LockoutAuditFailure failure) => failure switch
    {
        LockoutAuditFailure.EventIdConflict => "event_id_conflict",
        LockoutAuditFailure.InvalidSavedFacts => "invalid_saved_facts",
        LockoutAuditFailure.Rejected => "rejected",
        _ => "unavailable"
    };
}
