namespace Platform.Assignments.Contracts;

/// <summary>
/// Neutral, read-only count of successfully started attempts for one student and assignment.
/// </summary>
public interface IAttemptCounter
{
    /// <summary>
    /// A successful read without a counter row returns zero. Storage failures must propagate.
    /// The result is suitable for an early Access decision only; <see cref="IAttemptStore"/>
    /// remains the final atomic limit check.
    /// </summary>
    ValueTask<int> CountAsync(
        Guid assignmentId,
        string studentId,
        CancellationToken cancellationToken = default);
}
