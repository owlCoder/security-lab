using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Platform.Audit.Contracts;
using Platform.Identity.Entities;
using Platform.Identity.Helpers.Accounts;
using Platform.Identity.Interfaces.Credentials;
using Platform.Identity.Models.Accounts;
using Platform.Identity.Persistence;
using Platform.Identity.Persistence.Credentials;

namespace Platform.Identity.Tests.Helpers;

public static class LockoutAuditTestData
{
    public static async Task<List<LockoutAuditOutboxEntry>> FactsAsync(CustomWebApplicationFactory<Program> factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<PlatformIdentityDbContext>().LockoutAuditOutbox
            .AsNoTracking().OrderBy(x => x.LockoutStartedAt).ToListAsync();
    }

    public static async Task<LockoutAuditDelivery?> DeliveryAsync(CustomWebApplicationFactory<Program> factory, Guid eventId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<PlatformIdentityDbContext>().LockoutAuditDeliveries
            .AsNoTracking().SingleOrDefaultAsync(x => x.EventId == eventId);
    }

    public static async Task<AccountOperationResult<bool>> InvalidTransitionAsync(
        CustomWebApplicationFactory<Program> factory, string email, DateTimeOffset now) =>
        await AccountOperation.RunAsync(async () =>
        {
            await using var scope = factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ICredentialStore>()
                .LockIfLimitReachedAsync(email, 1, now, now);
            return true;
        });

    public static async Task<AccountOperationResult<int>> RewriteFactsAsync(
        CustomWebApplicationFactory<Program> factory, Guid id) =>
        await AccountOperation.RunAsync(async () =>
        {
            await using var scope = factory.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<PlatformIdentityDbContext>().LockoutAuditOutbox
                .Where(x => x.EventId == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.CorrelationId, "changed"));
        });

    public static async Task ReserveWithCorrelationAsync(CustomWebApplicationFactory<Program> factory,
        string email, DateTimeOffset now, string correlationId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var correlation = new Mock<ICorrelationContext>();
        correlation.Setup(x => x.CorrelationId).Returns(correlationId);
        var store = new EfCredentialStore(scope.ServiceProvider.GetRequiredService<PlatformIdentityDbContext>(), correlation.Object);
        await store.ReserveAttemptAsync(email, 1, now, now.AddMinutes(15));
        await store.ReserveAttemptAsync(email, 1, now, now.AddMinutes(15));
    }
    public static async Task<(bool Ack, bool RewriteFacts, bool DeleteFacts, bool DeleteDelivery)> RestrictedRuntimeAsync(
        string email, DateTimeOffset now)
    {
        await using var connection = new Npgsql.NpgsqlConnection(
            new Npgsql.NpgsqlConnectionStringBuilder(Platform.Identity.Tests.Integration.TestDatabaseFixture.ConnectionString)
            { Pooling = false }.ConnectionString);
        await connection.OpenAsync();
        await using (var setup = connection.CreateCommand())
        {
            setup.CommandText = """
                DO $$ BEGIN
                    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'idn05_outbox_runtime') THEN
                        CREATE ROLE idn05_outbox_runtime NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT;
                    END IF;
                END $$;
                GRANT USAGE ON SCHEMA identity TO idn05_outbox_runtime;
                GRANT SELECT, UPDATE ON identity.accounts TO idn05_outbox_runtime;
                GRANT SELECT, INSERT ON identity.lockout_audit_outbox TO idn05_outbox_runtime;
                GRANT SELECT, INSERT, UPDATE ON identity.lockout_audit_deliveries TO idn05_outbox_runtime;
                SET ROLE idn05_outbox_runtime;
                """;
            await setup.ExecuteNonQueryAsync();
        }
        await using var db = new PlatformIdentityDbContext(new DbContextOptionsBuilder<PlatformIdentityDbContext>()
            .UseNpgsql(connection).Options);
        var credentials = new EfCredentialStore(db);
        await credentials.ReserveAttemptAsync(email, 1, now, now.AddMinutes(15));
        await credentials.LockIfLimitReachedAsync(email, 1, now, now.AddMinutes(15));
        var store = new Platform.Identity.Persistence.Audit.EfLockoutAuditOutboxStore(db);
        var claimed = (AccountOperationResult<IReadOnlyList<Platform.Identity.Models.Audit.PendingLockoutAudit>>.Success)
            await store.ClaimDueAsync(10, now, TimeSpan.FromMinutes(1));
        var row = claimed.Value.Single();
        var ack = await store.AcknowledgeAsync(row.EventId, row.ClaimToken, now);
        var rewrite = await db.Database.SqlQueryRaw<bool>("SELECT has_table_privilege(current_user, 'identity.lockout_audit_outbox', 'UPDATE') AS \"Value\"").SingleAsync();
        var delete = await db.Database.SqlQueryRaw<bool>("SELECT has_table_privilege(current_user, 'identity.lockout_audit_outbox', 'DELETE') AS \"Value\"").SingleAsync();
        var deleteDelivery = await db.Database.SqlQueryRaw<bool>("SELECT has_table_privilege(current_user, 'identity.lockout_audit_deliveries', 'DELETE') AS \"Value\"").SingleAsync();
        return (ack is AccountOperationResult<bool>.Success { Value: true }, rewrite, delete, deleteDelivery);
    }

}
