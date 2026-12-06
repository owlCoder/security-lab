// ASN-04 TIM 15 (member 5: audit and API); ASN-07 prerequisite check wired in by Team 16 with Team 15's consent
using Microsoft.AspNetCore.Mvc;
using Platform.Access.Domain.Enums;
using Platform.Access.Middleware;
using Platform.Api.Modules.Assignments.Commands;
using Platform.AssignmentOverview.Prerequisites;
using Platform.Assignments.Application;
using Platform.Assignments.Contracts;
using Platform.Assignments.Domain.Models;
using Platform.Assignments.Domain.Results;
using Platform.Audit.Contracts;

namespace Platform.Api.Controllers.Assignments;

/// <summary>
/// ASN-04: a student starts an attempt; an attempt above <c>MaxAttempts</c> is refused without changing any result.
/// <para>
/// Order for every request: CSRF (cookie session) -> central Access middleware, action
/// <c>assignment.attempt.start</c> (401 without a valid session) -> Idempotency-Key (400) ->
/// GuardedStartAttemptService (ASN-07: assignment, IStartAttemptAuthorization, visibility, prerequisites) ->
/// StartAttemptService (assignment, IStartAttemptAuthorization, group, availability with the individual deadline,
/// IAttemptStore with the limit) -> audit.
/// </para>
/// <para>
/// Result Pattern: every outcome is a value (a reason code); the controller maps it to HTTP and never handles
/// exceptions.
/// </para>
/// <para>
/// ASN-07: a start with unmet prerequisites is refused on the server with 409 <c>prerequisite_not_met</c> and no
/// attempt is created. The body never lists the prerequisites; the student sees them in the ASN-02 list.
/// </para>
/// The student is always the session subject. Nothing in the body, query or headers can name another student;
/// the body is not read at all. An unknown assignment and a forbidden one give the same 403 answer, so a guessed ID
/// reveals nothing (SEC-01). The attempt limit is enforced by the attempt store atomically (member 1).
/// </summary>
[Route("api/assignments")]
public sealed class AssignmentAttemptsController(
    IAccessSubjectProvider subjects,
    AssignmentRequestActor actor,
    GuardedStartAttemptService startAttempt,
    IAssignmentRepository assignments,
    IAssignmentAuditWriter audit) : ControllerBase
{
    [HttpPost("{id:guid}/attempts")]
    [RequireAccess(AssignmentCommandActions.AttemptStart)]
    public async Task<IActionResult> StartAsync([FromRoute] Guid id, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";

        var subject = await subjects.GetSubjectAsync(HttpContext, cancellationToken);
        if (subject is not { State: AccountState.Active } || !actor.TrySet(subject.Id))
        {
            return Error(StatusCodes.Status401Unauthorized, AssignmentCommandErrorCodes.Unauthenticated);
        }

        var studentId = actor.ActorId!;

        if (!AssignmentCommandInput.TryReadIdempotencyKey(Request.Headers, out var requestId))
        {
            return Error(StatusCodes.Status400BadRequest, AssignmentCommandErrorCodes.InvalidInput);
        }

        if (id == Guid.Empty)
        {
            return await DeniedAsync(id, studentId);
        }

        // Result Pattern: every outcome of GuardedStartAttemptService (ASN-07) and StartAttemptService (ASN-04)
        // comes back as a reason code; nothing on this path throws or is caught.
        var result = await startAttempt.StartAttemptAsync(id, studentId, requestId, cancellationToken);

        if (result.AttemptId is { } attemptId)
        {
            await AuditAsync(id, studentId, AuditOutcome.Success, null, attemptId);
            return StatusCode(StatusCodes.Status201Created, new StartAttemptResponse(attemptId, id));
        }

        switch (result.ReasonCode)
        {
            case PrerequisiteReasonCodes.NotMet:
                await AuditAsync(id, studentId, AuditOutcome.Denied, AssignmentAuditReasonCodes.PrerequisiteNotMet);
                return Error(StatusCodes.Status409Conflict, AssignmentCommandErrorCodes.PrerequisiteNotMet);

            case StartAttemptReasonCodes.AttemptLimitReached:
                // ASN-04 acceptance: refused above the limit; no attempt is created and no result changes.
                await AuditAsync(id, studentId, AuditOutcome.Denied, AssignmentAuditReasonCodes.AttemptLimit);
                return Error(StatusCodes.Status409Conflict, AssignmentCommandErrorCodes.AttemptLimitReached);

            case StartAttemptReasonCodes.AssignmentUnavailable:
                // Not started yet, expired (ASN-03, after the student's individual deadline, ASN-06) or archived.
                await AuditAsync(id, studentId, AuditOutcome.Failure, AssignmentAuditReasonCodes.NotAvailable);
                return Error(StatusCodes.Status409Conflict, AssignmentCommandErrorCodes.AssignmentUnavailable);

            case PrerequisiteReasonCodes.Unavailable:
            case StartAttemptReasonCodes.StorageUnavailable:
                await AuditAsync(id, studentId, AuditOutcome.Failure, AssignmentAuditReasonCodes.StorageUnavailable);
                return Error(StatusCodes.Status503ServiceUnavailable, AssignmentCommandErrorCodes.ServiceUnavailable);

            default:
                // Unknown, hidden or forbidden assignment, or any other refusal: the same 403 (fail closed, SEC-01).
                return await DeniedAsync(id, studentId);
        }
    }

    private async Task<IActionResult> DeniedAsync(Guid assignmentId, string studentId)
    {
        await AuditAsync(assignmentId, studentId, AuditOutcome.Denied, AssignmentAuditReasonCodes.Forbidden);
        return Error(StatusCodes.Status403Forbidden, AssignmentCommandErrorCodes.AccessDenied);
    }

    // The course is taken from the stored assignment, only for the audit record. A failure here never changes
    // the answer that was already decided.
    private async Task AuditAsync(
        Guid assignmentId,
        string studentId,
        AuditOutcome outcome,
        string? reasonCode,
        Guid? attemptId = null)
    {
        string? courseId = null;
        if (assignmentId != Guid.Empty &&
            await assignments.TryGetByIdAsync(assignmentId, CancellationToken.None)
                is Result<Assignment?, ExternalCallError>.Success { Value: { } stored })
        {
            courseId = stored.CourseId;
        }

        await audit.TryWriteAsync(
            new AssignmentAuditRecord(
                AssignmentCommandActions.AttemptStart,
                outcome,
                assignmentId,
                courseId,
                studentId,
                reasonCode,
                AttemptId: attemptId),
            CancellationToken.None);
    }

    private ObjectResult Error(int status, string code) =>
        StatusCode(status, new AssignmentCommandError(code));
}
