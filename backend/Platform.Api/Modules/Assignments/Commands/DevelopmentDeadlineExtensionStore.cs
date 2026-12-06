// ASN-06 TIM 15 (member 1: deadline store), Development only
using Platform.Assignments.Contracts;
using Platform.Assignments.Domain.Models;
using Platform.Assignments.Domain.Results;
using Platform.Audit.Contracts;

namespace Platform.Api.Modules.Assignments.Commands;

/// <summary>
/// Individual deadlines of the Development host, kept in memory for the life of the process.
/// Singleton, so every request sees the same deadlines; <see cref="DevelopmentDeadlineExtensionStore"/> is the
/// per-request port over it.
/// </summary>
public sealed class DevelopmentDeadlineData
{
    internal SemaphoreSlim Gate { get; } = new(1, 1);

    internal Dictionary<(Guid AssignmentId, string StudentId), List<StudentDeadlineOverride>> History { get; } = [];

    internal StudentDeadlineOverride? Latest(Guid assignmentId, string studentId) =>
        History.TryGetValue((assignmentId, studentId), out var versions) && versions.Count > 0 ? versions[^1] : null;
}

/// <summary>
/// Development-only <see cref="IDeadlineExtensionStore"/> used when no ConnectionStrings:Assignments is set
/// (with it, <c>PostgresDeadlineExtensionStore</c> is used). It keeps the port contract with a Result for every
/// outcome:
/// <list type="bullet">
/// <item>both or neither (Audit D3): the success record goes to the central Audit module first, and the deadline is
/// kept only after it is recorded; a refused or failed audit write keeps nothing (<see cref="DeadlineSaveOutcome.Failed"/>);</item>
/// <item>a stale previous deadline (someone extended in the meantime) keeps nothing (<see cref="DeadlineSaveOutcome.Conflict"/>);</item>
/// <item>every extension is a new version; earlier ones stay (ASN-19 history).</item>
/// </list>
/// Data is lost on restart.
/// </summary>
public sealed class DevelopmentDeadlineExtensionStore(DevelopmentDeadlineData data, IAuditWriter central)
    : IDeadlineExtensionStore
{
    public async ValueTask<StudentDeadlineOverride?> GetAsync(
        Guid assignmentId,
        string studentId,
        CancellationToken cancellationToken = default)
    {
        var read = await TryGetAsync(assignmentId, studentId, cancellationToken);
        return read is Result<StudentDeadlineOverride?, ExternalCallError>.Success success ? success.Value : null;
    }

    public async ValueTask<Result<StudentDeadlineOverride?, ExternalCallError>> TryGetAsync(
        Guid assignmentId,
        string studentId,
        CancellationToken cancellationToken = default)
    {
        await data.Gate.WaitAsync(cancellationToken);
        try
        {
            return Result<StudentDeadlineOverride?, ExternalCallError>.Ok(data.Latest(assignmentId, studentId));
        }
        finally
        {
            data.Gate.Release();
        }
    }

    public async ValueTask<DeadlineSaveOutcome> SaveAsync(
        StudentDeadlineOverride deadlineOverride,
        DeadlineExtensionAuditEntry auditEntry,
        CancellationToken cancellationToken = default)
    {
        if (deadlineOverride is null || auditEntry is null ||
            auditEntry.Outcome != DeadlineExtensionAuditOutcome.Success ||
            auditEntry.AssignmentId != deadlineOverride.AssignmentId ||
            !string.Equals(auditEntry.StudentId, deadlineOverride.StudentId, StringComparison.Ordinal))
        {
            return DeadlineSaveOutcome.Failed;
        }

        var draft = AssignmentAuditDrafts.DeadlineExtended(deadlineOverride, auditEntry.CourseId);
        if (draft is null)
        {
            return DeadlineSaveOutcome.Failed;
        }

        await data.Gate.WaitAsync(cancellationToken);
        try
        {
            // Only an extension of the deadline that is stored now (no lost update).
            var latest = data.Latest(deadlineOverride.AssignmentId, deadlineOverride.StudentId);
            if (latest is not null && latest.DueAtUtc != deadlineOverride.PreviousDueAtUtc)
            {
                return DeadlineSaveOutcome.Conflict;
            }

            // D3: the record first; the decision is made, so a cancelled request must not lose it.
            var written = await ExternalCall.RunAsync(() => central.WriteAsync(draft, CancellationToken.None));
            if (written is not Result<AuditWriteResult, ExternalCallError>.Success { Value.IsRecorded: true })
            {
                return DeadlineSaveOutcome.Failed;
            }

            var key = (deadlineOverride.AssignmentId, deadlineOverride.StudentId);
            if (!data.History.TryGetValue(key, out var versions))
            {
                versions = [];
                data.History[key] = versions;
            }

            versions.Add(deadlineOverride);
            return DeadlineSaveOutcome.Saved;
        }
        finally
        {
            data.Gate.Release();
        }
    }
}
