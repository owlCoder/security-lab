using Npgsql;
using Platform.Assignments.Contracts;
using Platform.Assignments.Domain.Results;
using Platform.Assignments.Domain.ValueObjects;

namespace Platform.Api.Modules.Assignments.Persistence;

/// <summary>
/// Atomically creates an attempt only while the student's limit has not been reached.
/// Every outcome is a Result value: invalid input and the limit are checked here, and a database that cannot
/// answer becomes <see cref="AttemptStoreError.Unavailable"/> at the boundary (<see cref="ExternalCall"/>);
/// the transaction is then not committed, so nothing is created.
/// </summary>
public sealed class PostgresAttemptStore(NpgsqlDataSource dataSource, TimeProvider timeProvider) : IAttemptStore
{
    public async ValueTask<Result<Guid, AttemptStoreError>> TryStartAsync(
        Guid assignmentId, string studentId, string publishedLabRevisionId, int maxAttempts, Guid requestId,
        CancellationToken cancellationToken = default)
    {
        if (assignmentId == Guid.Empty || requestId == Guid.Empty || !PrincipalId.IsValid(studentId) ||
            string.IsNullOrWhiteSpace(publishedLabRevisionId) || maxAttempts < 1)
        {
            return Result<Guid, AttemptStoreError>.Fail(AttemptStoreError.InvalidRequest);
        }

        var stored = await ExternalCall.RunAsync(() =>
            StartInDatabaseAsync(assignmentId, studentId, publishedLabRevisionId, maxAttempts, requestId, cancellationToken));

        return stored switch
        {
            Result<Guid?, ExternalCallError>.Success { Value: { } attemptId } => Result<Guid, AttemptStoreError>.Ok(attemptId),
            Result<Guid?, ExternalCallError>.Success => Result<Guid, AttemptStoreError>.Fail(AttemptStoreError.LimitReached),
            _ => Result<Guid, AttemptStoreError>.Fail(AttemptStoreError.Unavailable)
        };
    }

    // Null: the limit is reached and nothing was created.
    private async ValueTask<Guid?> StartInDatabaseAsync(
        Guid assignmentId, string studentId, string publishedLabRevisionId, int maxAttempts, Guid requestId,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var ensure = new NpgsqlCommand("""
            INSERT INTO assignments.attempt_counters (assignment_id, student_id, attempts_used)
            VALUES (@assignment, @student, 0) ON CONFLICT (assignment_id, student_id) DO NOTHING;
            """, connection, transaction))
        {
            AddKey(ensure, assignmentId, studentId);
            await ensure.ExecuteNonQueryAsync(cancellationToken);
        }

        int used;
        await using (var lockCounter = new NpgsqlCommand("""
            SELECT attempts_used FROM assignments.attempt_counters
            WHERE assignment_id = @assignment AND student_id = @student FOR UPDATE;
            """, connection, transaction))
        {
            AddKey(lockCounter, assignmentId, studentId);
            used = Convert.ToInt32(await lockCounter.ExecuteScalarAsync(cancellationToken));
        }

        await using (var existing = new NpgsqlCommand("""
            SELECT id FROM assignments.attempts
            WHERE assignment_id = @assignment AND student_id = @student AND request_id = @request;
            """, connection, transaction))
        {
            AddKey(existing, assignmentId, studentId);
            existing.Parameters.AddWithValue("request", requestId);
            if (await existing.ExecuteScalarAsync(cancellationToken) is Guid attemptId)
            {
                await transaction.CommitAsync(cancellationToken);
                return attemptId;
            }
        }

        if (used >= maxAttempts)
        {
            await transaction.RollbackAsync(cancellationToken);
            return null;
        }

        var created = Guid.NewGuid();
        await using (var insert = new NpgsqlCommand("""
            INSERT INTO assignments.attempts
                (id, assignment_id, student_id, request_id, attempt_number, published_lab_revision_id, started_at_utc)
            VALUES (@id, @assignment, @student, @request, @number, @revision, @started);
            UPDATE assignments.attempt_counters SET attempts_used = @number
            WHERE assignment_id = @assignment AND student_id = @student;
            """, connection, transaction))
        {
            AddKey(insert, assignmentId, studentId);
            insert.Parameters.AddWithValue("id", created);
            insert.Parameters.AddWithValue("request", requestId);
            insert.Parameters.AddWithValue("number", used + 1);
            insert.Parameters.AddWithValue("revision", publishedLabRevisionId);
            insert.Parameters.AddWithValue("started", timeProvider.GetUtcNow().ToUniversalTime());
            await insert.ExecuteNonQueryAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return created;
    }

    private static void AddKey(NpgsqlCommand command, Guid assignmentId, string studentId)
    {
        command.Parameters.AddWithValue("assignment", assignmentId);
        command.Parameters.AddWithValue("student", studentId);
    }
}
