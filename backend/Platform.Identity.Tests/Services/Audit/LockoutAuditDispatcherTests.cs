using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Platform.Audit.Contracts;
using Platform.Identity.Enums.Audit;
using Platform.Identity.Interfaces.Audit;
using Platform.Identity.Models.Accounts;
using Platform.Identity.Models.Audit;
using Platform.Identity.Services.Audit;

namespace Platform.Identity.Tests.Services.Audit;

[TestFixture]
[Category("IDN-05")]
public sealed class LockoutAuditDispatcherTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
    private Mock<ILockoutAuditOutboxStore> store = null!;
    private Mock<ITrustedAuditWriter> writer = null!;
    private PendingLockoutAudit row = null!;
    private LockoutAuditDispatcher dispatcher = null!;

    [SetUp]
    public void SetUp()
    {
        store = new(MockBehavior.Strict);
        writer = new(MockBehavior.Strict);
        var clock = new Mock<TimeProvider>();
        clock.Setup(x => x.GetUtcNow()).Returns(Now);
        row = new(Guid.NewGuid(), Guid.NewGuid(), IdentityAuditPrincipal.ServiceActorId,
            "server-lockout-test", Now.AddMinutes(-1), Now.AddMinutes(14), 1, Guid.NewGuid());
        store.Setup(x => x.ClaimDueAsync(10, Now, TimeSpan.FromMinutes(2), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AccountOperationResult<IReadOnlyList<PendingLockoutAudit>>.Success(new[] { row }));
        dispatcher = new(store.Object, writer.Object, clock.Object, NullLogger<LockoutAuditDispatcher>.Instance);
    }

    [Test]
    public async Task Dispatch_Recorded_ShouldAcknowledgeSavedIdAndPreserveServiceContext()
    {
        // Arrange
        writer.Setup(x => x.WriteAsync(It.Is<AuditEventDraft>(d => d.EventId == row.EventId),
                It.Is<AuditContext>(c => c.CorrelationId == row.CorrelationId && c.Actor == AuditActor.ForService(row.ServiceActorId)),
                It.IsAny<CancellationToken>())).ReturnsAsync(AuditWriteResult.Recorded(row.EventId));
        store.Setup(x => x.AcknowledgeAsync(row.EventId, row.ClaimToken, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AccountOperationResult<bool>.Success(true));
        // Act
        var result = await dispatcher.DispatchAsync();
        // Assert
        Assert.That(result, Is.EqualTo(new AccountOperationResult<int>.Success(1)));
        store.Verify(x => x.AcknowledgeAsync(row.EventId, row.ClaimToken, Now, It.IsAny<CancellationToken>()), Times.Once);
        writer.VerifyAll();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Dispatch_UnavailableOrFaultedProvider_ShouldScheduleRetryWithoutAcknowledgement(bool fault)
    {
        // Arrange
        writer.Setup(x => x.WriteAsync(It.IsAny<AuditEventDraft>(), It.IsAny<AuditContext>(), It.IsAny<CancellationToken>()))
            .Returns(() => fault ? new ValueTask<AuditWriteResult>(FaultAsync()) : ValueTask.FromResult(AuditWriteResult.Unavailable()));
        store.Setup(x => x.ScheduleRetryAsync(row.EventId, row.ClaimToken, Now, Now.AddSeconds(2),
                LockoutAuditFailure.Unavailable, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AccountOperationResult<bool>.Success(true));
        // Act
        var result = await dispatcher.DispatchAsync();
        // Assert
        Assert.That(result, Is.EqualTo(new AccountOperationResult<int>.Success(0)));
        store.Verify(x => x.ScheduleRetryAsync(row.EventId, row.ClaimToken, Now, Now.AddSeconds(2),
            LockoutAuditFailure.Unavailable, It.IsAny<CancellationToken>()), Times.Once);
        store.Verify(x => x.AcknowledgeAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DateTimeOffset>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestCase(AuditRejectionCode.EventIdConflict, LockoutAuditFailure.EventIdConflict)]
    [TestCase(AuditRejectionCode.InvalidContext, LockoutAuditFailure.Rejected)]
    public async Task Dispatch_Rejected_ShouldParkAndNeverAcknowledge(AuditRejectionCode code, LockoutAuditFailure failure)
    {
        // Arrange
        writer.Setup(x => x.WriteAsync(It.IsAny<AuditEventDraft>(), It.IsAny<AuditContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(AuditWriteResult.Rejected(code));
        store.Setup(x => x.ParkAsync(row.EventId, row.ClaimToken, Now, failure, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AccountOperationResult<bool>.Success(true));
        // Act
        var result = await dispatcher.DispatchAsync();
        // Assert
        Assert.That(result, Is.EqualTo(new AccountOperationResult<int>.Success(0)));
        store.Verify(x => x.ParkAsync(row.EventId, row.ClaimToken, Now, failure, It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Dispatch_InvalidSavedActorOrCorrelation_ShouldParkWithoutWriter(bool invalidActor)
    {
        // Arrange
        var invalid = invalidActor ? row with { ServiceActorId = Guid.NewGuid() } : row with { CorrelationId = "client\ninput" };
        store.Setup(x => x.ClaimDueAsync(10, Now, TimeSpan.FromMinutes(2), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AccountOperationResult<IReadOnlyList<PendingLockoutAudit>>.Success(new[] { invalid }));
        store.Setup(x => x.ParkAsync(row.EventId, row.ClaimToken, Now, LockoutAuditFailure.InvalidSavedFacts, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AccountOperationResult<bool>.Success(true));
        // Act
        var result = await dispatcher.DispatchAsync();
        // Assert
        Assert.That(result, Is.EqualTo(new AccountOperationResult<int>.Success(0)));
        writer.Verify(x => x.WriteAsync(It.IsAny<AuditEventDraft>(), It.IsAny<AuditContext>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Dispatch_AcknowledgementUnavailable_ShouldLeaveRecordForReplay()
    {
        // Arrange
        writer.Setup(x => x.WriteAsync(It.IsAny<AuditEventDraft>(), It.IsAny<AuditContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(AuditWriteResult.Recorded(row.EventId));
        store.Setup(x => x.AcknowledgeAsync(row.EventId, row.ClaimToken, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AccountOperationResult<bool>.Failure());
        // Act
        var result = await dispatcher.DispatchAsync();
        // Assert
        Assert.That(result, Is.EqualTo(new AccountOperationResult<int>.Success(0)));
        store.Verify(x => x.ScheduleRetryAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DateTimeOffset>(),
            It.IsAny<DateTimeOffset>(), It.IsAny<LockoutAuditFailure>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Dispatch_CanceledBeforeClaim_ShouldReturnCanceled()
    {
        // Arrange
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        // Act
        var result = await dispatcher.DispatchAsync(canceled.Token);
        // Assert
        Assert.That(result, Is.TypeOf<AccountOperationResult<int>.Canceled>());
        store.Verify(x => x.ClaimDueAsync(It.IsAny<int>(), It.IsAny<DateTimeOffset>(), It.IsAny<TimeSpan>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    private static async Task<AuditWriteResult> FaultAsync()
    {
        await Task.Yield();
        _ = int.Parse("unavailable");
        return AuditWriteResult.Unavailable();
    }
}
