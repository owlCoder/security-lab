// ASN-04 TIM 15 (member 4: authorization)
using Platform.Assignments.Contracts;
using Platform.Assignments.Domain.Results;

namespace Platform.Api.Modules.Assignments.Commands;

/// <summary>
/// ASN-04: only an active student of the assignment's course may start an attempt.
/// The question is answered by the central membership source through <see cref="ICourseEnrollmentCheck"/>
/// (ASN-05, <c>CourseMembershipEnrollmentCheck</c>), so the rule exists in one place.
/// The course always comes from the stored assignment, never from the request (StartAttemptService passes it).
/// Fails closed: an empty ID or a membership source that cannot answer gives <c>false</c> (Result Pattern through
/// <see cref="ExternalCall"/>, no exception handling here).
/// Group membership and availability are checked later by StartAttemptService.
/// </summary>
public sealed class EnrollmentStartAttemptAuthorization(ICourseEnrollmentCheck enrollment) : IStartAttemptAuthorization
{
    public async ValueTask<bool> CanStartAsync(
        string studentId,
        Guid assignmentId,
        string courseId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(studentId) || assignmentId == Guid.Empty || string.IsNullOrWhiteSpace(courseId))
        {
            return false;
        }

        var enrolled = await ExternalCall.RunAsync(() =>
            enrollment.IsActiveStudentAsync(studentId, courseId, cancellationToken));

        return enrolled is Result<bool, ExternalCallError>.Success { Value: true };
    }
}
