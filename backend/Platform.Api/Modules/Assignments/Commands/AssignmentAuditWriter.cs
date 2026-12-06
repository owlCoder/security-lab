// ASN-04 / ASN-06 TIM 15 (member 5: audit and API)
using System.Globalization;
using Platform.Assignments.Contracts;
using Platform.Assignments.Domain.Results;
using Platform.Audit.Contracts;

namespace Platform.Api.Modules.Assignments.Commands;

/// <summary>
/// One security-relevant outcome of an assignment command. It names only what happened: the action, the outcome,
/// identifiers and a fixed reason code. It has no actor, time or correlation ID (the writer takes them from the
/// trusted server context) and no free text, so no answer, token, cookie or evaluator key can end up in it (AUD-03).
/// </summary>
public sealed record AssignmentAuditRecord(
    string Action,
    AuditOutcome Outcome,
    Guid AssignmentId,
    string? CourseId = null,
    string? StudentId = null,
    string? ReasonCode = null,
    DateTimeOffset? PreviousDueAtUtc = null,
    DateTimeOffset? NewDueAtUtc = null,
    Guid? AttemptId = null);

/// <summary>Records assignment command outcomes. Returns false when the record could not be stored.</summary>
public interface IAssignmentAuditWriter
{
    ValueTask<bool> TryWriteAsync(AssignmentAuditRecord record, CancellationToken cancellationToken = default);
}

// Reason codes of the assignment commands. Same format as reasonCode in the Audit catalog: ^[a-z][a-z0-9_]{0,31}$.
public static class AssignmentAuditReasonCodes
{
    public const string Forbidden = "forbidden";
    public const string AttemptLimit = "attempt_limit";
    public const string NotAvailable = "not_available";
    public const string StorageUnavailable = "storage_unavailable";
    public const string PrerequisiteNotMet = "prerequisite_not_met";
}

/// <summary>
/// Audit adapter of the Assignments module (ASN-04, ASN-06). It implements the module port
/// <see cref="IDeadlineExtensionAuditWriter"/> and <see cref="IAssignmentAuditWriter"/> and writes every record to:
/// <list type="number">
/// <item>the structured security log: actor, action, time, outcome, correlation ID, identifiers, reason code;</item>
/// <item>the central Audit module (<see cref="IAuditWriter"/>, Team 12), catalog schema version 1:
///   a refusal as <c>access.denied</c> (one record per refusal, as agreed with Team 12);
///   a failure as <c>assignment.deadline.extended</c> or <c>assignment.attempt.started</c>;
///   a started attempt as <c>assignment.attempt.started</c>.
///   A successful extension is written by IDeadlineExtensionStore.SaveAsync (member 1) through
///   ITransactionalAuditWriter in the transaction of the new deadline (D3), so it is only logged here.</item>
/// </list>
/// Actor: <see cref="AssignmentRequestActor"/> (session). Time: <see cref="TimeProvider"/>. Correlation ID:
/// <see cref="ICorrelationContext"/>. The course is the platform course GUID read from the stored assignment;
/// without it nothing is invented and the record is not sent centrally (alarm, result false). A failed write never
/// throws and never changes the decision of the use case. The central write uses CancellationToken.None, so a
/// cancelled HTTP request does not lose the record of a decision that was already made.
/// </summary>
public sealed class AssignmentAuditWriter(
    IAuditWriter central,
    ICorrelationContext correlation,
    AssignmentRequestActor actor,
    TimeProvider timeProvider,
    ILogger<AssignmentAuditWriter> logger)
    : IAssignmentAuditWriter, IDeadlineExtensionAuditWriter
{
    public const string PolicyVersion = "v1";
    public const string Anonymous = "anonymous";
    public const string NoCorrelation = "none";

    public async ValueTask<bool> TryWriteAsync(
        AssignmentAuditRecord record,
        CancellationToken cancellationToken = default)
    {
        if (record is null)
        {
            return false;
        }

        var logged = WriteSecurityLog(record);

        // The store records a successful extension in its own transaction (D3).
        if (record.Outcome == AuditOutcome.Success && record.Action == AssignmentCommandActions.DeadlineExtend)
        {
            return logged;
        }

        var draft = ToCentralDraftOrNull(record);
        if (draft is null)
        {
            Alarm(
                "Assignment audit not recorded centrally: no platform course or no valid record. Action={Action} Outcome={Outcome} CorrelationId={CorrelationId}",
                record.Action, record.Outcome, CorrelationId);
            return false;
        }

        // The decision is already made: a cancelled request must not lose its record. The central module is called
        // through ExternalCall, so its failure is a value here (Result Pattern) and never changes the answer.
        var written = await ExternalCall.RunAsync(() => central.WriteAsync(draft, CancellationToken.None));
        switch (written)
        {
            case Result<AuditWriteResult, ExternalCallError>.Success { Value.IsRecorded: true }:
                return true;

            case Result<AuditWriteResult, ExternalCallError>.Success { Value: var refused }:
                Alarm(
                    "Assignment audit not recorded centrally. Action={Action} Status={Status} Rejection={Rejection} CorrelationId={CorrelationId}",
                    record.Action, refused.Status, refused.RejectionCode, CorrelationId);
                return false;

            default:
                Alarm(
                    "Assignment audit write failed. Action={Action} CorrelationId={CorrelationId}",
                    record.Action, CorrelationId);
                return false;
        }
    }

    /// <summary>
    /// The central draft of a record: <c>access.denied</c> for Denied, otherwise the assignment event type.
    /// Null when the catalog would not accept it (no platform course, no valid identifiers, unknown reason).
    /// </summary>
    public static AuditEventDraft? ToCentralDraftOrNull(AssignmentAuditRecord? record)
    {
        if (record is null)
        {
            return null;
        }

        if (record.Outcome == AuditOutcome.Denied)
        {
            return ToCentralDraft(record);
        }

        return record.Action switch
        {
            AssignmentCommandActions.DeadlineExtend => AssignmentAuditDrafts.DeadlineExtended(
                record.Outcome,
                record.AssignmentId,
                record.CourseId,
                record.StudentId,
                record.PreviousDueAtUtc,
                record.NewDueAtUtc,
                record.ReasonCode),
            AssignmentCommandActions.AttemptStart => AssignmentAuditDrafts.AttemptStarted(
                record.Outcome,
                record.AssignmentId,
                record.CourseId,
                record.AttemptId,
                record.ReasonCode),
            _ => null,
        };
    }

    // ASN-06 port. ExtendDeadlineService calls it for Denied and Failure.
    public ValueTask<bool> TryWriteAsync(
        DeadlineExtensionAuditEntry entry,
        CancellationToken cancellationToken = default)
    {
        return entry is null
            ? ValueTask.FromResult(false)
            : TryWriteAsync(FromDeadlineEntry(entry), cancellationToken);
    }

    public static AssignmentAuditRecord FromDeadlineEntry(DeadlineExtensionAuditEntry entry) => new(
        AssignmentCommandActions.DeadlineExtend,
        entry.Outcome switch
        {
            DeadlineExtensionAuditOutcome.Success => AuditOutcome.Success,
            DeadlineExtensionAuditOutcome.Denied => AuditOutcome.Denied,
            _ => AuditOutcome.Failure,
        },
        entry.AssignmentId,
        entry.CourseId,
        entry.StudentId,
        entry.ReasonCode,
        entry.PreviousDueAtUtc,
        entry.NewDueAtUtc);

    /// <summary>
    /// <c>access.denied</c> draft: action, denial reason, policy ID and version, and the course when it is a GUID.
    /// No student ID, no deadline, no free text. Actor, time and correlation ID are added by the Audit module.
    /// </summary>
    public static AuditEventDraft ToCentralDraft(AssignmentAuditRecord record) => new(
        AuditEventTypes.AccessDenied,
        AuditOutcome.Denied,
        CourseId: Guid.TryParseExact(record.CourseId, "D", out var course) && course != Guid.Empty ? course : null,
        Details: new Dictionary<string, string>
        {
            ["action"] = record.Action,
            ["denialReason"] = "policy_denied",
            ["policyId"] = PolicyIdFor(record),
            ["policyVersion"] = PolicyVersion,
        });

    // asn04.attempt_limit, asn04.forbidden, asn06.forbidden ...
    public static string PolicyIdFor(AssignmentAuditRecord record)
    {
        var prefix = record.Action == AssignmentCommandActions.AttemptStart ? "asn04." : "asn06.";
        var reason = IsCode(record.ReasonCode) ? record.ReasonCode! : AssignmentAuditReasonCodes.Forbidden;
        return prefix + reason;
    }

    private string CorrelationId => string.IsNullOrWhiteSpace(correlation.CorrelationId)
        ? NoCorrelation
        : correlation.CorrelationId!;

    // Technical alarm for operations. A broken log sink is a value (ExternalCall), never an exception here.
    private void Alarm(string message, params object?[] values) =>
        ExternalCall.Run(() =>
        {
            logger.LogError(message, values);
            return true;
        });

    private bool WriteSecurityLog(AssignmentAuditRecord record)
    {
        var logged = ExternalCall.Run(() =>
        {
            var level = record.Outcome == AuditOutcome.Success ? LogLevel.Information : LogLevel.Warning;

            // Structured values only, never concatenated into the message. Every value is an ID, a fixed code
            // or a timestamp; a reason code that does not match the code format is not written.
            logger.Log(
                level,
                new EventId(5404, "AssignmentAudit"),
                "Assignment audit. Actor={Actor} Action={Action} Time={Time} Outcome={Outcome} CorrelationId={CorrelationId} " +
                "AssignmentId={AssignmentId} CourseId={CourseId} StudentId={StudentId} Reason={Reason} " +
                "PreviousDueAt={PreviousDueAt} NewDueAt={NewDueAt} AttemptId={AttemptId}",
                actor.ActorId ?? Anonymous,
                record.Action,
                timeProvider.GetUtcNow().ToString("O", CultureInfo.InvariantCulture),
                record.Outcome.ToString().ToLowerInvariant(),
                CorrelationId,
                record.AssignmentId,
                record.CourseId ?? "-",
                AccountIdOrDash(record.StudentId),
                IsCode(record.ReasonCode) ? record.ReasonCode : "-",
                Timestamp(record.PreviousDueAtUtc),
                Timestamp(record.NewDueAtUtc),
                record.AttemptId?.ToString("D") ?? "-");

            return true;
        });

        // A broken log sink must not change the use case; the caller gets false.
        return logged is Result<bool, ExternalCallError>.Success { Value: true };
    }

    // Only an account GUID goes to the security log, never an index number or other personal data.
    private static string AccountIdOrDash(string? value) =>
        Guid.TryParse(value, out var id) && id != Guid.Empty ? id.ToString("D") : "-";

    private static string Timestamp(DateTimeOffset? value) =>
        value?.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) ?? "-";

    // ^[a-z][a-z0-9_]{0,31}$ without a regex allocation.
    internal static bool IsCode(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 32 || value[0] is < 'a' or > 'z')
        {
            return false;
        }

        foreach (var c in value)
        {
            if (c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '_'))
            {
                return false;
            }
        }

        return true;
    }
}
