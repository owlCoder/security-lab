// ASN-04 / ASN-06 TIM 15 (member 5: audit and API)
using Microsoft.Extensions.DependencyInjection.Extensions;
using Platform.Access.Composition;
using Platform.Access.Domain.Enums;
using Platform.Access.Domain.Models;
using Platform.Access.Middleware;
using Platform.Assignments.Application;
using Platform.Assignments.Contracts;
using Platform.Identity.Interfaces.Sessions;

namespace Platform.Api.Modules.Assignments.Commands;

/// <summary>
/// Host composition of the two assignment commands:
/// <list type="bullet">
/// <item>ASN-04 POST /api/assignments/{id}/attempts (AssignmentAttemptsController -> GuardedStartAttemptService
/// (ASN-07, Team 16) -> StartAttemptService)</item>
/// <item>ASN-06 POST /api/assignments/{id}/deadline-extensions (DeadlineExtensionsController -> ExtendDeadlineService)</item>
/// </list>
/// Must run after AddAssignments (ASN-05 registers ICourseEnrollmentCheck, IGroupMembership and the repository)
/// and before AddAccessControl(), which freezes the catalog of actions and policies.
/// <para>
/// Ports: authorization (member 4) comes from AddAssignmentsAccess; without it everything is denied. The stores (member 1) are PostgreSQL when
/// ConnectionStrings:Assignments is set (AddAssignmentsPostgres, called after this method, replaces them); without
/// it Development keeps them in memory and every other environment answers 503 (fail closed).
/// Every port answers with a value (Result Pattern); nothing on the command path throws.
/// </para>
/// </summary>
public static class AssignmentCommandsModule
{
    public static IServiceCollection AddAssignmentCommands(
        this IServiceCollection services,
        IHostEnvironment? environment = null)
    {
        services.AddAccessAction<AssignmentAttemptStartPolicy>(
            new ActionDefinition(AssignmentCommandActions.AttemptStart, ActionScope.Authenticated, null, false));

        services.AddAccessAction<AssignmentDeadlineExtendPolicy>(
            new ActionDefinition(AssignmentCommandActions.DeadlineExtend, ActionScope.Authenticated, null, false));

        // Decorator around the current subject provider, same pattern as ASN-05.
        var original = services.LastOrDefault(d => !d.IsKeyedService && d.ServiceType == typeof(IAccessSubjectProvider));
        if (original is not null)
        {
            services.Remove(original);
        }

        services.AddScoped<IAccessSubjectProvider>(sp =>
            new AssignmentCommandSubjectProvider(
                CreateInner(sp, original),
                sp.GetRequiredService<ISessionManager>()));

        // Audit (member 5): one adapter for both use cases; actor, time and correlation from the server context.
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<AssignmentRequestActor>();
        services.AddScoped<AssignmentAuditWriter>();
        services.AddScoped<IAssignmentAuditWriter>(sp => sp.GetRequiredService<AssignmentAuditWriter>());
        services.AddScoped<IDeadlineExtensionAuditWriter>(sp => sp.GetRequiredService<AssignmentAuditWriter>());

        // Member 4: the real adapters come from AddAssignmentsAccess (Modules/AssignmentsAccess), registered before
        // this method, so these TryAdd defaults only apply when it is missing: then nobody may start or extend
        // (deny by default, ACC-05).
        services.TryAddScoped<IStartAttemptAuthorization, DenyAllStartAttemptAuthorization>();
        services.TryAddScoped<IDeadlineExtensionAuthorization, DenyAllDeadlineExtensionAuthorization>();

        // Member 1 without a database, Development only: both stores in memory (lost on restart). The deadline
        // store keeps D3: the success record goes to the central Audit module before the deadline is kept.
        if (environment?.IsDevelopment() == true)
        {
            services.TryAddSingleton<DevelopmentAttemptStore>();
            services.TryAddSingleton<IAttemptStore>(sp => sp.GetRequiredService<DevelopmentAttemptStore>());

            services.TryAddSingleton<DevelopmentDeadlineData>();
            services.TryAddScoped<IDeadlineExtensionStore, DevelopmentDeadlineExtensionStore>();
        }

        // Fail-closed defaults for every other environment without a database (see FailClosedAssignmentPorts).
        services.TryAddSingleton<IAttemptStore, UnavailableAttemptStore>();
        services.TryAddSingleton<IDeadlineExtensionStore, UnavailableDeadlineExtensionStore>();

        // Use cases of members 2 and 3 (Result Pattern).
        services.TryAddScoped<StartAttemptService>();
        services.TryAddScoped<ExtendDeadlineService>();

        return services;
    }

    private static IAccessSubjectProvider CreateInner(IServiceProvider sp, ServiceDescriptor? original) =>
        original switch
        {
            null => new AnonymousAccessSubjectProvider(),
            { ImplementationInstance: IAccessSubjectProvider instance } => instance,
            { ImplementationFactory: { } factory } => (IAccessSubjectProvider)factory(sp),
            _ => (IAccessSubjectProvider)ActivatorUtilities.CreateInstance(sp, original.ImplementationType!),
        };
}
