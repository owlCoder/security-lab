using Platform.Assignments.Domain.Results;

namespace Platform.Assignments.Contracts;

// ASN-04 TIM 15 (member 1: attempt store)
// Why the store did not start an attempt. Returned as a value (Result Pattern); the store never throws for it.
public enum AttemptStoreError
{
    /// <summary>The student has used every allowed attempt; nothing was created (ASN-04).</summary>
    LimitReached = 1,

    /// <summary>The request is not valid (empty ID, invalid student, no revision, limit below 1).</summary>
    InvalidRequest = 2,

    /// <summary>The store could not answer (database down, port not connected); nothing was created.</summary>
    Unavailable = 3
}

public interface IAttemptStore
{
    /// <summary>
    /// Checks the limit and creates the attempt as one atomic step. The same <paramref name="requestId"/> of the
    /// same student for the same assignment returns the same attempt and uses one slot only (ATT-01).
    /// </summary>
    ValueTask<Result<Guid, AttemptStoreError>> TryStartAsync(
        Guid assignmentId,
        string studentId,
        string publishedLabRevisionId,
        int maxAttempts,
        Guid requestId,
        CancellationToken cancellationToken = default);
}
