using Platform.Assignments.Domain.Models;
using Platform.Assignments.Domain.Results;

namespace Platform.Assignments.Contracts;

// KT1 TIM 15
public interface IAssignmentRepository
{
    ValueTask<Assignment?> GetByIdAsync(
        Guid assignmentId,
        CancellationToken cancellationToken = default);

    ValueTask<IReadOnlyList<Assignment>> GetForCoursesAsync(
        IReadOnlyCollection<string> courseIds,
        CancellationToken cancellationToken = default);

    ValueTask AddAsync(
        Assignment assignment,
        CancellationToken cancellationToken = default);

    ValueTask UpdateAsync(
        Assignment assignment,
        CancellationToken cancellationToken = default);

    // ASN-04 / ASN-06 TIM 15 (member 5): the read used by the two commands, as a Result (no exception handling
    // in the use cases). Success with null: the assignment does not exist. Failure: the storage could not answer.
    // The default turns a failing implementation (including ones of other teams) into a value at the boundary.
    ValueTask<Result<Assignment?, ExternalCallError>> TryGetByIdAsync(
        Guid assignmentId,
        CancellationToken cancellationToken = default) =>
        ExternalCall.RunAsync(() => GetByIdAsync(assignmentId, cancellationToken));
}
