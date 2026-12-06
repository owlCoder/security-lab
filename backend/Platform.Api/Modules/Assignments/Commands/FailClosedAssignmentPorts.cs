// ASN-04 / ASN-06 TIM 15 (member 5: audit and API)
using Platform.Assignments.Contracts;
using Platform.Assignments.Domain.Models;
using Platform.Assignments.Domain.Results;

namespace Platform.Api.Modules.Assignments.Commands;

// Host defaults for the ports of Team 15 members. They are registered with TryAdd, and a later registration of the
// real adapter replaces them (DI resolves the last registration), so they never compete with the real
// implementation. Until then every request is refused (deny by default, ACC-05) and nothing is kept in memory.
// Result Pattern: a port that is not connected answers with a value (Unavailable / Failed -> 503), never by
// throwing.
//   IStartAttemptAuthorization, IDeadlineExtensionAuthorization -> member 4 (authorization)
//   IAttemptStore, IDeadlineExtensionStore                       -> member 1 (database, migrations)

public sealed class DenyAllStartAttemptAuthorization : IStartAttemptAuthorization
{
    public ValueTask<bool> CanStartAsync(
        string studentId,
        Guid assignmentId,
        string courseId,
        CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(false);
}

public sealed class DenyAllDeadlineExtensionAuthorization : IDeadlineExtensionAuthorization
{
    public ValueTask<bool> CanExtendAsync(
        string actorId,
        Guid assignmentId,
        string courseId,
        CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(false);
}

public sealed class UnavailableAttemptStore : IAttemptStore
{
    public ValueTask<Result<Guid, AttemptStoreError>> TryStartAsync(
        Guid assignmentId,
        string studentId,
        string publishedLabRevisionId,
        int maxAttempts,
        Guid requestId,
        CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(Result<Guid, AttemptStoreError>.Fail(AttemptStoreError.Unavailable));
}

public sealed class UnavailableDeadlineExtensionStore : IDeadlineExtensionStore
{
    // Readers that only show a deadline (ASN-02 list) see no individual deadline, so the general one applies:
    // never a longer deadline than allowed.
    public ValueTask<StudentDeadlineOverride?> GetAsync(
        Guid assignmentId,
        string studentId,
        CancellationToken cancellationToken = default) =>
        ValueTask.FromResult<StudentDeadlineOverride?>(null);

    // ExtendDeadlineService decides on this read, so it gets the truth: the store cannot answer (503).
    public ValueTask<Result<StudentDeadlineOverride?, ExternalCallError>> TryGetAsync(
        Guid assignmentId,
        string studentId,
        CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(Result<StudentDeadlineOverride?, ExternalCallError>.Fail(ExternalCallError.Unavailable));

    public ValueTask<DeadlineSaveOutcome> SaveAsync(
        StudentDeadlineOverride deadlineOverride,
        DeadlineExtensionAuditEntry auditEntry,
        CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(DeadlineSaveOutcome.Failed);
}
