using Platform.Identity.Enums.Audit;
using Platform.Identity.Interfaces.Audit;
using Platform.Identity.Interfaces.Credentials;
using Platform.Identity.Models.Accounts;
using Platform.Identity.Models.Audit;
using Platform.Identity.Services.Audit;
using Platform.Identity.Tests.Helpers;

namespace Platform.Identity.Tests.Integration.Persistence.Audit;

[TestFixture]
[Category("IDN-05")]
[NonParallelizable]
public sealed class LockoutAuditOutboxIntegrationTests : IntegrationTestBase
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    [TestCase(true)]
    [TestCase(false)]
    public async Task Lock_BothTransitionPaths_ShouldSaveExactlyOneFactAndDelivery(bool reservePath)
    {
        // Arrange
        var user = await UserTestData.AddAsync(Factory, "transition@example.com", "Password-123!");
        var store = GetService<ICredentialStore>();
        await store.ReserveAttemptAsync(user.Email, 1, Now, Now.AddMinutes(15));
        // Act
        if (reservePath)
            await store.ReserveAttemptAsync(user.Email, 1, Now, Now.AddMinutes(15));
        else
            await store.LockIfLimitReachedAsync(user.Email, 1, Now, Now.AddMinutes(15));
        await store.LockIfLimitReachedAsync(user.Email, 1, Now, Now.AddMinutes(15));
        // Assert
        var fact = (await LockoutAuditTestData.FactsAsync(Factory)).Single();
        var delivery = await LockoutAuditTestData.DeliveryAsync(Factory, fact.EventId);
        Assert.Multiple(() =>
        {
            Assert.That(fact.AccountId, Is.EqualTo(user.Id));
            Assert.That(fact.EventId, Is.Not.EqualTo(Guid.Empty));
            Assert.That(fact.ServiceActorId, Is.EqualTo(IdentityAuditPrincipal.ServiceActorId));
            Assert.That(fact.LockoutStartedAt, Is.EqualTo(Now));
            Assert.That(fact.LockoutEnd, Is.EqualTo(Now.AddMinutes(15)));
            Assert.That(delivery!.NextAttemptAt, Is.EqualTo(Now));
            Assert.That(delivery.Attempts, Is.Zero);
        });
    }

    [Test]
    public async Task Lock_UnknownOrBelowLimit_ShouldSaveNoFacts()
    {
        // Arrange
        var user = await UserTestData.AddAsync(Factory, "below@example.com", "Password-123!");
        var store = GetService<ICredentialStore>();
        // Act
        await store.ReserveAttemptAsync(user.Email, 3, Now, Now.AddMinutes(15));
        await store.LockIfLimitReachedAsync(user.Email, 3, Now, Now.AddMinutes(15));
        await store.ReserveAttemptAsync("unknown@example.com", 1, Now, Now.AddMinutes(15));
        await store.LockIfLimitReachedAsync("unknown@example.com", 1, Now, Now.AddMinutes(15));
        // Assert
        Assert.That(await LockoutAuditTestData.FactsAsync(Factory), Is.Empty);
    }

    [Test]
    public async Task Lock_ConcurrentPaths_ShouldSaveOneTransition()
    {
        // Arrange
        var user = await UserTestData.AddAsync(Factory, "parallel@example.com", "Password-123!");
        var first = GetService<ICredentialStore>();
        var second = GetService<ICredentialStore>();
        await first.ReserveAttemptAsync(user.Email, 1, Now, Now.AddMinutes(15));
        // Act
        await Task.WhenAll(first.ReserveAttemptAsync(user.Email, 1, Now, Now.AddMinutes(15)),
            second.LockIfLimitReachedAsync(user.Email, 1, Now, Now.AddMinutes(15)));
        // Assert
        Assert.That(await LockoutAuditTestData.FactsAsync(Factory), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Lock_OutboxConstraintFails_ShouldRollBackAccountChange()
    {
        // Arrange
        var user = await UserTestData.AddAsync(Factory, "rollback@example.com", "Password-123!");
        await GetService<ICredentialStore>().ReserveAttemptAsync(user.Email, 1, Now, Now.AddMinutes(15));
        // Act
        var result = await LockoutAuditTestData.InvalidTransitionAsync(Factory, user.Email, Now);
        // Assert
        var stored = await GetAsync<Platform.Identity.Entities.UserAccount>(user.Id);
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.TypeOf<AccountOperationResult<bool>.Failure>());
            Assert.That(stored!.LockoutEnd, Is.Null);
            Assert.That(stored.FailedLoginCount, Is.EqualTo(1));
        });
        Assert.That(await LockoutAuditTestData.FactsAsync(Factory), Is.Empty);
    }

    [Test]
    public async Task Lock_ExpiredAndReachedAgain_ShouldKeepBothImmutableFacts()
    {
        // Arrange
        var user = await UserTestData.AddAsync(Factory, "again@example.com", "Password-123!");
        var store = GetService<ICredentialStore>();
        await store.ReserveAttemptAsync(user.Email, 1, Now, Now.AddMinutes(15));
        await store.LockIfLimitReachedAsync(user.Email, 1, Now, Now.AddMinutes(15));
        var later = Now.AddMinutes(16);
        // Act
        await store.ReserveAttemptAsync(user.Email, 1, later, later.AddMinutes(15));
        await store.LockIfLimitReachedAsync(user.Email, 1, later, later.AddMinutes(15));
        // Assert
        var facts = await LockoutAuditTestData.FactsAsync(Factory);
        Assert.That(facts.Select(x => x.LockoutStartedAt), Is.EqualTo(new[] { Now, later }));
        Assert.That(facts.Select(x => x.EventId).Distinct().Count(), Is.EqualTo(2));
        Assert.That(await LockoutAuditTestData.RewriteFactsAsync(Factory, facts[0].EventId),
            Is.TypeOf<AccountOperationResult<int>.Failure>());
    }

    [TestCase("server-confirmed-123", "server-confirmed-123")]
    [TestCase("untrusted\nvalue", null)]
    public async Task Lock_ServerCorrelation_ShouldPersistValidOrGeneratedValue(string correlation, string? expected)
    {
        // Arrange
        var user = await UserTestData.AddAsync(Factory, "correlation@example.com", "Password-123!");
        // Act
        await LockoutAuditTestData.ReserveWithCorrelationAsync(Factory, user.Email, Now, correlation);
        // Assert
        var fact = (await LockoutAuditTestData.FactsAsync(Factory)).Single();
        Assert.That(fact.CorrelationId, Does.Match("^[A-Za-z0-9._-]{1,64}$"));
        if (expected is not null)
            Assert.That(fact.CorrelationId, Is.EqualTo(expected));
        else
            Assert.That(fact.CorrelationId, Is.Not.EqualTo(correlation));
    }

    [Test]
    public async Task Claim_ConcurrentCallers_ShouldNotShareRows_AndExpiredLeaseCanBeReclaimed()
    {
        // Arrange
        var user = await UserTestData.AddAsync(Factory, "lease@example.com", "Password-123!");
        await LockoutAuditTestData.ReserveWithCorrelationAsync(Factory, user.Email, Now, "lease-test");
        var first = GetService<ILockoutAuditOutboxStore>();
        var second = GetService<ILockoutAuditOutboxStore>();
        // Act
        var claims = await Task.WhenAll(first.ClaimDueAsync(10, Now, TimeSpan.FromMinutes(1)),
            second.ClaimDueAsync(10, Now, TimeSpan.FromMinutes(1)));
        // Assert
        var original = claims.SelectMany(Value).Single();
        var reclaimed = Value(await second.ClaimDueAsync(10, Now.AddMinutes(2), TimeSpan.FromMinutes(1))).Single();
        Assert.Multiple(() =>
        {
            Assert.That(reclaimed.EventId, Is.EqualTo(original.EventId));
            Assert.That(reclaimed.ClaimToken, Is.Not.EqualTo(original.ClaimToken));
            Assert.That(reclaimed.Attempt, Is.EqualTo(2));
            Assert.That(reclaimed.CorrelationId, Is.EqualTo(original.CorrelationId));
            Assert.That(reclaimed.LockoutStartedAt, Is.EqualTo(original.LockoutStartedAt));
        });
        Assert.That(await first.AcknowledgeAsync(original.EventId, original.ClaimToken, Now.AddMinutes(2)),
            Is.EqualTo(new AccountOperationResult<bool>.Success(false)));
        Assert.That(await second.AcknowledgeAsync(reclaimed.EventId, reclaimed.ClaimToken, Now.AddMinutes(2)),
            Is.EqualTo(new AccountOperationResult<bool>.Success(true)));
        Assert.That(Value(await first.ClaimDueAsync(10, Now.AddMinutes(4), TimeSpan.FromMinutes(1))), Is.Empty);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Claim_ParkedOrFutureRetry_ShouldNotReturnRow(bool park)
    {
        // Arrange
        var user = await UserTestData.AddAsync(Factory, "due@example.com", "Password-123!");
        await LockoutAuditTestData.ReserveWithCorrelationAsync(Factory, user.Email, Now, "due-test");
        var store = GetService<ILockoutAuditOutboxStore>();
        var row = Value(await store.ClaimDueAsync(10, Now, TimeSpan.FromMinutes(1))).Single();
        // Act
        var result = park
            ? await store.ParkAsync(row.EventId, row.ClaimToken, Now, LockoutAuditFailure.Rejected)
            : await store.ScheduleRetryAsync(row.EventId, row.ClaimToken, Now, Now.AddMinutes(2), LockoutAuditFailure.Unavailable);
        // Assert
        Assert.That(result, Is.EqualTo(new AccountOperationResult<bool>.Success(true)));
        Assert.That(Value(await store.ClaimDueAsync(10, Now.AddMinutes(1), TimeSpan.FromMinutes(1))), Is.Empty);
        Assert.That(Value(await store.ClaimDueAsync(10, Now.AddMinutes(3), TimeSpan.FromMinutes(1))).Count,
            Is.EqualTo(park ? 0 : 1));
    }

    [Test]
    public async Task Deliver_RestrictedRuntime_ShouldCaptureAndAcknowledgeWithoutFactMutationRights()
    {
        // Arrange
        var user = await UserTestData.AddAsync(Factory, "restricted@example.com", "Password-123!");
        // Act
        var result = await LockoutAuditTestData.RestrictedRuntimeAsync(user.Email, Now);
        // Assert
        Assert.That(result, Is.EqualTo((true, false, false, false)));
        Assert.That(await LockoutAuditTestData.FactsAsync(Factory), Has.Count.EqualTo(1));
    }

    private static IReadOnlyList<PendingLockoutAudit> Value(AccountOperationResult<IReadOnlyList<PendingLockoutAudit>> result)
    {
        Assert.That(result, Is.TypeOf<AccountOperationResult<IReadOnlyList<PendingLockoutAudit>>.Success>());
        return ((AccountOperationResult<IReadOnlyList<PendingLockoutAudit>>.Success)result).Value;
    }
}
