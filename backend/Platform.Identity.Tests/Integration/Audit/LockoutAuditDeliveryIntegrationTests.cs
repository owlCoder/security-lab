using System.Net;
using System.Net.Http.Json;
using Platform.Identity.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using Platform.Audit.Composition;
using Platform.Audit.Contracts;
using Platform.Audit.Infrastructure.Persistence;
using Platform.Identity.Interfaces.Audit;
using Platform.Identity.Models.Accounts;
using Platform.Identity.Models.Audit;
using Platform.Identity.Options.Login;
using Platform.Identity.Services.Audit;
using Platform.Identity.Tests.Helpers;

namespace Platform.Identity.Tests.Integration.Audit;

[TestFixture]
[Category("IDN-05")]
[NonParallelizable]
public sealed class LockoutAuditDeliveryIntegrationTests : IntegrationTestBase
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
    private string runtime = null!;
    private Mock<TimeProvider> clock = null!;

    [OneTimeSetUp]
    public async Task PrepareRuntime() => runtime = await AuditTestData.CreateRestrictedRuntimeAsync();

    [SetUp]
    public void ResetClock()
    {
        clock = new Mock<TimeProvider>();
        clock.Setup(x => x.GetUtcNow()).Returns(Now);
    }

    [Test]
    public async Task Dispatch_AuditUnavailableThenRecovered_ShouldRetainLockoutAndDeliverOnce()
    {
        // Arrange
        var user = await UserTestData.AddAsync(Factory, "retry-delivery@example.com", "Password-123!");
        await LockoutAuditTestData.ReserveWithCorrelationAsync(Factory, user.Email, Now, "retry-" + user.Id.ToString("N"));
        var fact = (await LockoutAuditTestData.FactsAsync(Factory)).Single();
        using var host = HostWithRuntime();
        await AuditTestData.SetInsertAllowedAsync(false);
        // Act
        var unavailable = await DispatchAsync(host);
        await AuditTestData.SetInsertAllowedAsync(true);
        clock.Setup(x => x.GetUtcNow()).Returns(Now.AddSeconds(3));
        var recovered = await DispatchAsync(host);
        // Assert
        var stored = await GetAsync<Platform.Identity.Entities.UserAccount>(user.Id);
        var delivery = await LockoutAuditTestData.DeliveryAsync(Factory, fact.EventId);
        var rows = await AuditTestData.GetByCorrelationAsync(host, fact.CorrelationId);
        Assert.Multiple(() =>
        {
            Assert.That(unavailable, Is.EqualTo(new AccountOperationResult<int>.Success(0)));
            Assert.That(recovered, Is.EqualTo(new AccountOperationResult<int>.Success(1)));
            Assert.That(stored!.LockoutEnd, Is.EqualTo(Now.AddMinutes(15)));
            Assert.That(delivery!.Attempts, Is.EqualTo(2));
            Assert.That(delivery.AcknowledgedAt, Is.Not.Null);
            Assert.That(rows, Has.Count.EqualTo(1));
            Assert.That(rows[0].ActorId, Is.EqualTo(IdentityAuditPrincipal.ServiceActorId));
            Assert.That(rows[0].ActorKind, Is.EqualTo(AuditActorKind.Service));
        });
    }

    [Test]
    public async Task Dispatch_RestartAfterRecordedBeforeAck_ShouldReplaySameFactsWithoutSecondAudit()
    {
        // Arrange
        var user = await UserTestData.AddAsync(Factory, "restart@example.com", "Password-123!");
        await LockoutAuditTestData.ReserveWithCorrelationAsync(Factory, user.Email, Now, "restart-" + user.Id.ToString("N"));
        var original = (AccountOperationResult<IReadOnlyList<PendingLockoutAudit>>.Success)
            await GetService<ILockoutAuditOutboxStore>().ClaimDueAsync(10, Now, TimeSpan.FromMinutes(1));
        var saved = original.Value.Single();
        using (var firstHost = HostWithRuntime())
        {
            await using var scope = firstHost.Services.CreateAsyncScope();
            var message = (AuditMappingResult<AccountLockoutAuditMessage>.Success)AccountLockoutAuditMapper.Create(
                saved.EventId, saved.AccountId, saved.CorrelationId, saved.LockoutStartedAt, saved.LockoutEnd);
            var first = await scope.ServiceProvider.GetRequiredService<ITrustedAuditWriter>()
                .WriteAsync(message.Value.Draft, message.Value.Context);
            Assert.That(first.IsRecorded, Is.True);
        }
        clock.Setup(x => x.GetUtcNow()).Returns(Now.AddMinutes(2));
        // Act: a new host/scope after the original lease expires, with no original in-memory delivery state.
        using var restarted = HostWithRuntime();
        var result = await DispatchAsync(restarted);
        // Assert
        Assert.That(result, Is.EqualTo(new AccountOperationResult<int>.Success(1)));
        Assert.That(await AuditTestData.GetByCorrelationAsync(restarted, saved.CorrelationId), Has.Count.EqualTo(1));
        Assert.That((await LockoutAuditTestData.DeliveryAsync(Factory, saved.EventId))!.AcknowledgedAt, Is.Not.Null);
    }

    [Test]
    public async Task Dispatch_TwoDispatchers_ShouldAcknowledgeOneAuditRecord()
    {
        // Arrange
        var user = await UserTestData.AddAsync(Factory, "two-dispatchers@example.com", "Password-123!");
        await LockoutAuditTestData.ReserveWithCorrelationAsync(Factory, user.Email, Now, "two-" + user.Id.ToString("N"));
        var fact = (await LockoutAuditTestData.FactsAsync(Factory)).Single();
        using var first = HostWithRuntime();
        using var second = HostWithRuntime();
        // Act
        var results = await Task.WhenAll(DispatchAsync(first), DispatchAsync(second));
        // Assert
        Assert.That(results.Cast<AccountOperationResult<int>.Success>().Sum(x => x.Value), Is.EqualTo(1));
        Assert.That(await AuditTestData.GetByCorrelationAsync(first, fact.CorrelationId), Has.Count.EqualTo(1));
        Assert.That((await LockoutAuditTestData.DeliveryAsync(Factory, fact.EventId))!.AcknowledgedAt, Is.Not.Null);
    }

    [Test]
    public async Task Worker_SavedTransition_ShouldDeliverWithoutHttpRequest()
    {
        // Arrange
        var user = await UserTestData.AddAsync(Factory, "background@example.com", "Password-123!");
        await LockoutAuditTestData.ReserveWithCorrelationAsync(Factory, user.Email, Now, "worker-" + user.Id.ToString("N"));
        var fact = (await LockoutAuditTestData.FactsAsync(Factory)).Single();
        using var host = HostWithRuntime(workerEnabled: true);
        // Act: starting the host starts the registered worker; no HTTP request or manual dispatcher call.
        _ = host.Services;
        var deadline = DateTime.UtcNow.AddSeconds(15);
        var delivery = await LockoutAuditTestData.DeliveryAsync(Factory, fact.EventId);
        while (delivery!.AcknowledgedAt is null && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
            delivery = await LockoutAuditTestData.DeliveryAsync(Factory, fact.EventId);
        }
        // Assert
        Assert.That(delivery.AcknowledgedAt, Is.Not.Null);
        Assert.That(await AuditTestData.GetByCorrelationAsync(host, fact.CorrelationId), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Login_LockingRequest_ShouldPersistServerCorrelationInsteadOfClientHeader()
    {
        // Arrange
        var user = await UserTestData.AddAsync(Factory, "http-transition@example.com", "Password-123!");
        using var loginHost = HostForLogin();
        using var client = loginHost.CreateCsrfClient();
        client.DefaultRequestHeaders.Add("X-Correlation-ID", "client-chosen-value");
        // Act
        using var response = await client.PostAsJsonAsync("/api/auth/login", new { email = user.Email, password = "Wrong-password-123!" });
        // Assert
        var saved = (await LockoutAuditTestData.FactsAsync(Factory)).Single();
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(saved.CorrelationId, Is.EqualTo(response.Headers.GetValues("X-Correlation-ID").Single()));
            Assert.That(saved.CorrelationId, Is.Not.EqualTo("client-chosen-value"));
            Assert.That(saved.AccountId, Is.EqualTo(user.Id));
        });
    }

    private static WebApplicationFactory<Program> HostForLogin() =>
        Factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Identity:Lockout:MaxFailedAccessAttempts", "1");
            builder.UseSetting("RateLimiting:Login:PermitLimit", "10000");
        });

    private static async Task<AccountOperationResult<int>> DispatchAsync(WebApplicationFactory<Program> host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<LockoutAuditDispatcher>().DispatchAsync();
    }

    private WebApplicationFactory<Program> HostWithRuntime(bool workerEnabled = false) =>
        Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<AuditDbContext>();
            services.RemoveAll<DbContextOptions<AuditDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AuditDbContext>>();
            services.RemoveAll<ITrustedAuditWriter>();
            services.AddAuditPersistence(runtime);
            services.RemoveAll<TimeProvider>();
            services.AddSingleton(clock.Object);
            services.PostConfigure<LockoutAuditOptions>(options => options.Enabled = workerEnabled);
        }));
}
