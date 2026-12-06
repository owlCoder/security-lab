// ASN-04 TIM 15 (member 1: attempt store), Development only
using Platform.Assignments.Contracts;
using Platform.Assignments.Domain.Results;
using Platform.Assignments.Domain.ValueObjects;

namespace Platform.Api.Modules.Assignments.Commands;

/// <summary>
/// Development-only <see cref="IAttemptStore"/> kept in memory, used when no ConnectionStrings:Assignments is set
/// (with it, <c>PostgresAttemptStore</c> is used). It keeps the port contract:
/// <list type="bullet">
/// <item>the limit check and the new attempt are one step under a lock, so two parallel requests cannot both
/// take the last slot (ASN-04: above <c>MaxAttempts</c> nothing is created);</item>
/// <item>the same request ID for the same student and assignment returns the same attempt and uses one slot only
/// (ATT-01, double click); the same key from another student or for another assignment never returns
/// someone else's attempt.</item>
/// </list>
/// Every outcome is a Result value. Data is lost on restart.
/// </summary>
public sealed class DevelopmentAttemptStore : IAttemptStore
{
    private readonly Lock _gate = new();
    private readonly Dictionary<(Guid AssignmentId, string StudentId), int> _counts = [];
    private readonly Dictionary<(Guid AssignmentId, string StudentId, Guid RequestId), Guid> _byRequest = [];

    public ValueTask<Result<Guid, AttemptStoreError>> TryStartAsync(
        Guid assignmentId,
        string studentId,
        string publishedLabRevisionId,
        int maxAttempts,
        Guid requestId,
        CancellationToken cancellationToken = default)
    {
        if (assignmentId == Guid.Empty || requestId == Guid.Empty || !PrincipalId.IsValid(studentId) ||
            string.IsNullOrWhiteSpace(publishedLabRevisionId) || maxAttempts < 1)
        {
            return Answer(Result<Guid, AttemptStoreError>.Fail(AttemptStoreError.InvalidRequest));
        }

        lock (_gate)
        {
            if (_byRequest.TryGetValue((assignmentId, studentId, requestId), out var existing))
            {
                return Answer(Result<Guid, AttemptStoreError>.Ok(existing));
            }

            var used = _counts.GetValueOrDefault((assignmentId, studentId));
            if (used >= maxAttempts)
            {
                return Answer(Result<Guid, AttemptStoreError>.Fail(AttemptStoreError.LimitReached));
            }

            var attemptId = Guid.NewGuid();
            _counts[(assignmentId, studentId)] = used + 1;
            _byRequest[(assignmentId, studentId, requestId)] = attemptId;
            return Answer(Result<Guid, AttemptStoreError>.Ok(attemptId));
        }
    }

    public int CountFor(Guid assignmentId, string studentId)
    {
        lock (_gate)
        {
            return _counts.GetValueOrDefault((assignmentId, studentId));
        }
    }

    private static ValueTask<Result<Guid, AttemptStoreError>> Answer(Result<Guid, AttemptStoreError> result) =>
        ValueTask.FromResult(result);
}
