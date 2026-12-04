using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore.Storage;
using Moq;
using System.Data.Common;
using Platform.Api.Modules.SessionSecurity.Sessions;
using Platform.Audit.Contracts;
using Platform.Identity.Enums;
using Platform.Identity.Interfaces.Sessions;
using Platform.Identity.Persistence;
using Platform.Identity.Tests.Helpers;

// IDN-11 TIM 09
namespace Platform.Identity.Tests.Integration.Persistence.Sessions;

/// <summary>
/// IDN-06 / IDN-11 (#485): <c>SensitiveChangeSessionRotation</c> over PostgreSQL. The rotation joins only the
/// caller's open identity transaction, for the duration of the call, and its token change and session.rotated record
/// are committed or rolled back with that transaction.
/// </summary>
[TestFixture]
[NonParallelizable]
[Category("IDN-11")]
public sealed class SensitiveChangeSessionRotationTests : IntegrationTestBase
{
    private const string Password = "Password123!";
    private const string CorrelationId = "corr-485-rotation";

    [Test]
    public async Task RotateInTransactionAsync_WithoutTheCallersOpenTransaction_ShouldRefuse_AndKeepTheSession()
    {
        // Arrange
        var user = await UserTestData.AddAsync(Factory, "rotation-a@example.com", Password);
        var (token, _) = await SessionTestData.CreateAsync(Factory, user.Id, AuthLevel.Active);
        var notOpen = new Mock<DbTransaction>().Object;
        await using var scope = Factory.Services.CreateAsyncScope();

        // Act
        var rotated = await scope.ServiceProvider.GetRequiredService<ISensitiveChangeSessionRotation>()
            .RotateInTransactionAsync(token, user.Id, CorrelationId, notOpen, CancellationToken.None);
        var session = await SessionTestData.FindByTokenAsync(Factory, token);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(rotated, Is.Null);
            Assert.That(session, Is.Not.Null);
            Assert.That(session!.RevokedAt, Is.Null);
            Assert.That(scope.ServiceProvider.GetRequiredService<ISessionRotationTransaction>().Current, Is.Null);
        });
    }

    [Test]
    public async Task RotateInTransactionAsync_InTheCallersTransaction_ShouldRotateOnlyWithItsCommit_AndLeaveTheJoin()
    {
        // Arrange
        var user = await UserTestData.AddAsync(Factory, "rotation-b@example.com", Password);
        var (oldToken, _) = await SessionTestData.CreateAsync(Factory, user.Id, AuthLevel.Active);
        // One scope, as a request has: the rotation must see the transaction of the same identity context.
        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformIdentityDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();

        // Act
        var rotated = await scope.ServiceProvider.GetRequiredService<ISensitiveChangeSessionRotation>().RotateInTransactionAsync(
            oldToken, user.Id, CorrelationId, transaction.GetDbTransaction(), CancellationToken.None);
        var joinedAfterTheCall = scope.ServiceProvider.GetRequiredService<ISessionRotationTransaction>().Current;
        var oldBeforeCommit = await SessionTestData.FindByTokenAsync(Factory, oldToken);
        var recordsBeforeCommit = await AuditTestData.RowsAsync(user.Id, AuditEventTypes.SessionRotated);
        await transaction.CommitAsync();
        var oldAfterCommit = await SessionTestData.FindByTokenAsync(Factory, oldToken);
        var newAfterCommit = await SessionTestData.FindByTokenAsync(Factory, rotated!.Token);
        var recordsAfterCommit = await AuditTestData.RowsAsync(user.Id, AuditEventTypes.SessionRotated);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(joinedAfterTheCall, Is.Null, "only the call itself joins the transaction");
            Assert.That(oldBeforeCommit, Is.Not.Null, "nothing is visible before the caller commits");
            Assert.That(recordsBeforeCommit, Is.Empty);
            Assert.That(oldAfterCommit, Is.Null);
            Assert.That(newAfterCommit, Is.Not.Null);
            Assert.That(recordsAfterCommit.Select(row => row.Outcome), Is.EqualTo(new[] { "Success" }));
        });
    }

    [Test]
    public async Task RotateInTransactionAsync_WhenTheCallerRollsBack_ShouldKeepTheOldSession_AndStoreNoRecord()
    {
        // Arrange
        var user = await UserTestData.AddAsync(Factory, "rotation-c@example.com", Password);
        var (oldToken, oldSession) = await SessionTestData.CreateAsync(Factory, user.Id, AuthLevel.Active);
        // One scope, as a request has: the rotation must see the transaction of the same identity context.
        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformIdentityDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();

        // Act
        var rotated = await scope.ServiceProvider.GetRequiredService<ISensitiveChangeSessionRotation>().RotateInTransactionAsync(
            oldToken, user.Id, CorrelationId, transaction.GetDbTransaction(), CancellationToken.None);
        await transaction.RollbackAsync();
        var old = await SessionTestData.FindByTokenAsync(Factory, oldToken);
        var replacement = await SessionTestData.FindByTokenAsync(Factory, rotated!.Token);
        var records = await AuditTestData.RowsAsync(user.Id, AuditEventTypes.SessionRotated);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(old, Is.Not.Null);
            Assert.That(old!.TokenHash, Is.EqualTo(oldSession.TokenHash));
            Assert.That(old.RevokedAt, Is.Null);
            Assert.That(replacement, Is.Null);
            Assert.That(records, Is.Empty);
        });
    }
}
