using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;
using Platform.Audit.Contracts;
using Platform.Identity.Services.Audit;
using Platform.Identity.Entities;
using Platform.Identity.Interfaces.Credentials;
using Platform.Identity.Models.Credentials;
using Platform.Identity.Persistence;

namespace Platform.Identity.Persistence.Credentials;

internal sealed partial class EfCredentialStore(PlatformIdentityDbContext db, ICorrelationContext? correlation = null) : ICredentialStore
{
    public Task<CredentialRecord?> FindByEmailAsync(string normalizedEmail, CancellationToken ct = default) =>
        db.Accounts
            .AsNoTracking()
            .Where(account => account.Email == normalizedEmail)
            .Select(account => new CredentialRecord(
                account.Id, account.Status, account.PasswordHash, account.Role, account.FailedLoginCount, account.LockoutEnd))
            .FirstOrDefaultAsync(ct);

    // The account transition and both outbox rows are one PostgreSQL statement. A persistence
    // failure aborts the statement, so a committed lockout cannot lose its durable evidence.
    public async Task<bool> ReserveAttemptAsync(
        string normalizedEmail, int maxAttempts, DateTimeOffset now, DateTimeOffset lockoutEnd, CancellationToken ct = default)
    {
        var eventId = Guid.CreateVersion7();
        var serviceActorId = IdentityAuditPrincipal.ServiceActorId;
        var correlationId = ResolveCorrelationId();
        var counters = await db.Database.SqlQuery<int>($"""
            WITH changed AS (
                UPDATE identity.accounts
                SET lockout_end = CASE WHEN failed_login_count >= {maxAttempts} THEN {lockoutEnd} ELSE lockout_end END,
                    failed_login_count = CASE WHEN failed_login_count >= {maxAttempts} THEN 0 ELSE failed_login_count + 1 END
                WHERE email = {normalizedEmail} AND (lockout_end IS NULL OR lockout_end <= {now})
                RETURNING id, failed_login_count, lockout_end
            ), fact AS (
                INSERT INTO identity.lockout_audit_outbox
                    (event_id, account_id, service_actor_id, correlation_id, lockout_started_at, lockout_end)
                SELECT {eventId}, id, {serviceActorId}, {correlationId}, {now}, lockout_end
                FROM changed WHERE failed_login_count = 0
                RETURNING event_id, lockout_started_at
            ), delivery AS (
                INSERT INTO identity.lockout_audit_deliveries (event_id, next_attempt_at)
                SELECT event_id, lockout_started_at FROM fact
            )
            SELECT failed_login_count AS "Value" FROM changed
            """).ToListAsync(ct);
        return counters is [> 0];
    }

    public async Task<DateTimeOffset?> LockIfLimitReachedAsync(
        string normalizedEmail, int maxAttempts, DateTimeOffset now, DateTimeOffset lockoutEnd, CancellationToken ct = default)
    {
        var eventId = Guid.CreateVersion7();
        var serviceActorId = IdentityAuditPrincipal.ServiceActorId;
        var correlationId = ResolveCorrelationId();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            WITH changed AS (
                UPDATE identity.accounts SET lockout_end = {lockoutEnd}, failed_login_count = 0
                WHERE email = {normalizedEmail} AND failed_login_count >= {maxAttempts}
                    AND (lockout_end IS NULL OR lockout_end <= {now})
                RETURNING id, lockout_end
            ), fact AS (
                INSERT INTO identity.lockout_audit_outbox
                    (event_id, account_id, service_actor_id, correlation_id, lockout_started_at, lockout_end)
                SELECT {eventId}, id, {serviceActorId}, {correlationId}, {now}, lockout_end FROM changed
                RETURNING event_id, lockout_started_at
            )
            INSERT INTO identity.lockout_audit_deliveries (event_id, next_attempt_at)
            SELECT event_id, lockout_started_at FROM fact
            """, ct);

        // A fresh read retains the existing public contract, including another caller's lockout.
        return await db.Accounts.Where(a => a.Email == normalizedEmail)
            .Select(a => a.LockoutEnd).FirstOrDefaultAsync(ct);
    }

    private string ResolveCorrelationId() => correlation?.CorrelationId is { } id && CorrelationPattern().IsMatch(id)
        ? id : Guid.NewGuid().ToString("N");

    [GeneratedRegex(@"\A[A-Za-z0-9._-]{1,64}\z", RegexOptions.CultureInvariant)]
    private static partial Regex CorrelationPattern();

    public async Task<bool> TryClearFailuresAsync(
        Guid accountId, string verifiedPasswordHash, DateTimeOffset now, CancellationToken ct = default) =>
        await NotLocked(now)
            .Where(a => a.Id == accountId && a.PasswordHash == verifiedPasswordHash)
            .ExecuteUpdateAsync(set => set
                .SetProperty(a => a.FailedLoginCount, 0)
                .SetProperty(a => a.LockoutEnd, (DateTimeOffset?)null), ct) == 1;

    private IQueryable<UserAccount> NotLocked(DateTimeOffset now) =>
        db.Accounts.Where(a => a.LockoutEnd == null || a.LockoutEnd <= now);
}
