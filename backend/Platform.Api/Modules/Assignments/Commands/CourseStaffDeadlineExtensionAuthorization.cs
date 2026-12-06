// ASN-06 TIM 15 (member 4: authorization)
using Platform.Access.Contracts;
using Platform.Access.Domain.Enums;
using Platform.Access.Domain.Models;
using Platform.Assignments.Contracts;
using Platform.Assignments.Domain.Results;

namespace Platform.Api.Modules.Assignments.Commands;

/// <summary>
/// ASN-06: who may give a student a later deadline on an assignment. Answered from the central course membership
/// (ACC-02, <see cref="IMembershipReader"/>), for the course of the stored assignment (never from the request):
/// <list type="bullet">
/// <item>an active teacher of the course may;</item>
/// <item>an active assistant may only when the teacher delegated exactly this action to them
/// (<see cref="AssignmentCommandActions.DeadlineExtend"/> in <see cref="CourseMembership.DelegatedActions"/>);</item>
/// <item>everyone else, a left or suspended member, a non-GUID ID and a membership source that cannot answer:
/// no (deny by default, ACC-05). The source is called through <see cref="ExternalCall"/>, so its failure is a value.</item>
/// </list>
/// </summary>
public sealed class CourseStaffDeadlineExtensionAuthorization(IMembershipReader memberships)
    : IDeadlineExtensionAuthorization
{
    public async ValueTask<bool> CanExtendAsync(
        string actorId,
        Guid assignmentId,
        string courseId,
        CancellationToken cancellationToken = default)
    {
        if (assignmentId == Guid.Empty ||
            !Guid.TryParse(actorId, out var actor) || actor == Guid.Empty ||
            !Guid.TryParse(courseId, out var course) || course == Guid.Empty)
        {
            return false;
        }

        var read = await ExternalCall.RunAsync(() => memberships.GetAsync(actor, course, cancellationToken));
        if (read is not Result<CourseMembership?, ExternalCallError>.Success { Value: { } membership } ||
            membership.AccountId != actor ||
            membership.CourseId != course ||
            membership.Status != MembershipStatus.Active)
        {
            return false;
        }

        return membership.Role switch
        {
            CourseRole.Teacher => true,
            CourseRole.Assistant => membership.DelegatedActions?.Contains(AssignmentCommandActions.DeadlineExtend) == true,
            _ => false
        };
    }
}
