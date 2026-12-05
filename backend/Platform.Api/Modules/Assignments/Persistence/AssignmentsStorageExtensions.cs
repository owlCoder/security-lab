using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Platform.Assignments.Contracts;
using Platform.Audit.Application;
using Platform.Audit.Contracts;

namespace Platform.Api.Modules.Assignments.Persistence;

/// <summary>Registers Stela's PostgreSQL adapters when ConnectionStrings:Assignments is configured.</summary>
public static class AssignmentsStorageExtensions
{
    public static IServiceCollection AddAssignmentsPostgres(this IServiceCollection services, string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString)) return services;

        services.TryAddSingleton(TimeProvider.System);
        services.Replace(ServiceDescriptor.Singleton<AssignmentsDataSource>(_ =>
            new AssignmentsDataSource(NpgsqlDataSource.Create(connectionString))));
        services.Replace(ServiceDescriptor.Singleton<IAssignmentRepository>(sp =>
            new PostgresAssignmentRepository(sp.GetRequiredService<AssignmentsDataSource>().Value)));
        services.Replace(ServiceDescriptor.Singleton<IAttemptStore>(sp =>
            new PostgresAttemptStore(sp.GetRequiredService<AssignmentsDataSource>().Value, sp.GetRequiredService<TimeProvider>())));
        services.Replace(ServiceDescriptor.Singleton<IAttemptCounter>(sp =>
            new PostgresAttemptCounter(sp.GetRequiredService<AssignmentsDataSource>().Value)));
        services.Replace(ServiceDescriptor.Singleton<IAssignmentFactsReader>(sp =>
            new PostgresAssignmentFactsReader(
                sp.GetRequiredService<AssignmentsDataSource>().Value,
                sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<IAttemptCounter>())));
        services.Replace(ServiceDescriptor.Scoped<IDeadlineExtensionStore>(sp =>
            new PostgresDeadlineExtensionStore(
                sp.GetRequiredService<AssignmentsDataSource>().Value,
                sp.GetRequiredService<Platform.Audit.Contracts.ITransactionalAuditWriter>(),
                sp.GetRequiredService<ICorrelationContext>())));
        return services;
    }
}

public sealed class AssignmentsDataSource(NpgsqlDataSource value) : IAsyncDisposable, IDisposable
{
    public NpgsqlDataSource Value { get; } = value;
    public ValueTask DisposeAsync() => Value.DisposeAsync();
    public void Dispose() => Value.Dispose();
}
