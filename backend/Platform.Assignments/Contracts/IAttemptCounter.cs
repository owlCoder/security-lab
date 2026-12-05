namespace Platform.Assignments.Contracts;

/// <summary>Read-only number of started attempts for one assignment and student.</summary>
public interface IAttemptCounter
{
    ValueTask<int> CountAsync(
        Guid assignmentId,
        string studentId,
        CancellationToken cancellationToken = default);
}
