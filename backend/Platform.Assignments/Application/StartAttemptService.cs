using Platform.Assignments.Contracts;
using Platform.Assignments.Domain.Enums;
using Platform.Assignments.Domain.Models;
using Platform.Assignments.Domain.Results;

namespace Platform.Assignments.Application;

// ASN-04 TIM 15
/// <summary>
/// Use case "a student starts an attempt". Order: assignment, authorization (member 4), group (ASN-05),
/// availability with the student's individual deadline (ASN-06), then the attempt store, which checks the limit and creates the attempt atomically (member 1).
/// Every outcome is returned as a <see cref="Result{TValue, TError}"/> (Result Pattern); the service does not
/// throw and does not handle exceptions. Calls into other modules go through <see cref="ExternalCall"/> or a
/// Result-returning port, so a failing source is a value here too (fail closed).
/// </summary>
public sealed class StartAttemptService
{
    private readonly IAssignmentRepository _assignmentRepository;
    private readonly IAttemptStore _attemptStore;
    private readonly IStartAttemptAuthorization _authorization;
    private readonly IGroupMembership _groupMembership;
    private readonly IDeadlineExtensionStore? _deadlines;
    private readonly TimeProvider _timeProvider;

    public StartAttemptService(
        IAssignmentRepository assignmentRepository,
        IAttemptStore attemptStore,
        IStartAttemptAuthorization authorization,
        IGroupMembership groupMembership,
        IDeadlineExtensionStore? deadlines = null,
        TimeProvider? timeProvider = null)
    {
        _assignmentRepository = assignmentRepository;
        _attemptStore = attemptStore;
        _authorization = authorization;
        _groupMembership = groupMembership;
        _deadlines = deadlines;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async ValueTask<Result<Guid, StartAttemptError>> StartAttemptAsync(
        Guid assignmentId,
        string studentId,
        Guid requestId,
        CancellationToken cancellationToken = default)
    {
        var loaded = await _assignmentRepository.TryGetByIdAsync(assignmentId, cancellationToken);
        if (loaded is not Result<Assignment?, ExternalCallError>.Success { Value: var found })
        {
            return Fail(StartAttemptError.StorageUnavailable);
        }

        if (found is not { } assignment || string.IsNullOrWhiteSpace(studentId))
        {
            return Fail(StartAttemptError.Forbidden);
        }

        // Member 4: the student may start an attempt on this course. A failing check denies (fail closed).
        var allowed = await ExternalCall.RunAsync(() =>
            _authorization.CanStartAsync(studentId, assignment.Id, assignment.CourseId, cancellationToken));
        if (allowed is not Result<bool, ExternalCallError>.Success { Value: true })
        {
            return Fail(StartAttemptError.Forbidden);
        }

        // ASN-05: a student of another group gets the same denial as any unauthorized caller,
        // before availability or the attempt limit are revealed.
        if (!await IsInAssignmentGroupAsync(assignment, studentId, cancellationToken))
        {
            return Fail(StartAttemptError.Forbidden);
        }

        var availability = await AvailabilityForAsync(assignment, studentId, cancellationToken);
        if (availability is not Result<AssignmentAvailability, StartAttemptError>.Success { Value: var available })
        {
            return Fail(StartAttemptError.StorageUnavailable);
        }

        if (available != AssignmentAvailability.Available)
        {
            return Fail(StartAttemptError.NotAvailable);
        }

        var started = await _attemptStore.TryStartAsync(
            assignment.Id,
            studentId,
            assignment.PublishedLabRevisionId,
            assignment.MaxAttempts,
            requestId,
            cancellationToken);

        return started switch
        {
            Result<Guid, AttemptStoreError>.Success success => Result<Guid, StartAttemptError>.Ok(success.Value),
            Result<Guid, AttemptStoreError>.Failure { Error: AttemptStoreError.LimitReached } =>
                Fail(StartAttemptError.AttemptLimitReached),
            Result<Guid, AttemptStoreError>.Failure { Error: AttemptStoreError.InvalidRequest } =>
                Fail(StartAttemptError.Forbidden),
            _ => Fail(StartAttemptError.StorageUnavailable)
        };
    }

    // ASN-06: an individual deadline extends the start window of this student only. It is read only when the
    // general deadline has passed; a store that cannot answer gives StorageUnavailable, never a guessed deadline.
    private async ValueTask<Result<AssignmentAvailability, StartAttemptError>> AvailabilityForAsync(
        Assignment assignment,
        string studentId,
        CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        var general = assignment.GetAvailability(now);
        if (general != AssignmentAvailability.Expired || _deadlines is null)
        {
            return Result<AssignmentAvailability, StartAttemptError>.Ok(general);
        }

        var individual = await _deadlines.TryGetAsync(assignment.Id, studentId, cancellationToken);
        return individual is Result<StudentDeadlineOverride?, ExternalCallError>.Success { Value: var extension }
            ? Result<AssignmentAvailability, StartAttemptError>.Ok(
                assignment.GetAvailability(now, extension?.DueAtUtc))
            : Result<AssignmentAvailability, StartAttemptError>.Fail(StartAttemptError.StorageUnavailable);
    }

    // ASN-05
    // Runs after IStartAttemptAuthorization has confirmed an active student of the course,
    // so enrollment is already established here. A group assignment additionally requires
    // membership in exactly the group stored on the assignment (never a value from the request).
    // Fail closed: a membership source that cannot answer denies access.
    private async ValueTask<bool> IsInAssignmentGroupAsync(
        Assignment assignment,
        string studentId,
        CancellationToken cancellationToken)
    {
        var isGroupMember = false;

        if (assignment.Scope == AssignmentScope.Group)
        {
            var membership = await ExternalCall.RunAsync(() => _groupMembership.IsGroupMemberAsync(
                studentId,
                assignment.CourseId,
                assignment.GroupId!,
                cancellationToken));

            isGroupMember = membership is Result<bool, ExternalCallError>.Success { Value: true };
        }

        return AssignmentGroupPolicy.DecideVisibility(
            assignment.Scope,
            isEnrolled: true,
            isGroupMember).Allowed;
    }

    private static Result<Guid, StartAttemptError> Fail(StartAttemptError error) =>
        Result<Guid, StartAttemptError>.Fail(error);
}
