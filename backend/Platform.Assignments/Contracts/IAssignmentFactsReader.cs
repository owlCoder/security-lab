namespace Platform.Assignments.Contracts;

/// <summary>
/// Neutral, read-only source of assignment facts for another module.
/// It performs no authorization and never accepts a client-supplied current time.
/// </summary>
public interface IAssignmentFactsReader
{
    /// <summary>
    /// Returns <see langword="null"/> only when the assignment does not exist.
    /// Storage failures must propagate so callers do not interpret them as valid facts.
    /// </summary>
    ValueTask<AssignmentFacts?> GetAsync(
        Guid assignmentId,
        string studentId,
        CancellationToken cancellationToken = default);
}
