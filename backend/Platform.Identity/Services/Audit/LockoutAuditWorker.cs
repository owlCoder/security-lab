using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Platform.Identity.Helpers.Accounts;
using Platform.Identity.Models.Accounts;
using Platform.Identity.Options.Login;

namespace Platform.Identity.Services.Audit;

public sealed class LockoutAuditWorker(IServiceScopeFactory scopes, IOptions<LockoutAuditOptions> options,
    ILogger<LockoutAuditWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
            return;
        while (!stoppingToken.IsCancellationRequested)
        {
            var batch = await AccountOperation.RunAsync(async () =>
            {
                await using var scope = scopes.CreateAsyncScope();
                return await scope.ServiceProvider.GetRequiredService<LockoutAuditDispatcher>().DispatchAsync(stoppingToken);
            }, stoppingToken);
            if (batch is not AccountOperationResult<AccountOperationResult<int>>.Success
                { Value: AccountOperationResult<int>.Success } && !stoppingToken.IsCancellationRequested)
                logger.LogError("Lockout audit background processing unavailable; persisted leases allow recovery.");
            await AccountOperation.RunAsync(async () =>
            {
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                return true;
            }, stoppingToken);
        }
    }
}
