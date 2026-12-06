using Npgsql;
using Platform.Api.Modules.Assignments.Commands;
using Platform.Assignments.Contracts;
using Platform.Assignments.Domain.Enums;
using Platform.Assignments.Domain.Models;
using Platform.Assignments.Domain.Results;
using Platform.Assignments.Domain.ValueObjects;
using Platform.Audit.Application;
using Platform.Audit.Contracts;

namespace Platform.Api.Modules.Assignments.Persistence;

/// <summary>
/// Stores a new individual deadline and its successful audit event in the same database transaction.
/// A stale previous deadline is rejected, so concurrent extensions never overwrite one another.
/// Result Pattern: every outcome is a value. A database that cannot answer becomes a value at the boundary
/// (<see cref="ExternalCall"/>); the transaction is then not committed, so neither the deadline nor its record is kept.
/// </summary>
public sealed class PostgresDeadlineExtensionStore(
    NpgsqlDataSource dataSource,
    ITransactionalAuditWriter transactionalAudit,
    ICorrelationContext correlation) : IDeadlineExtensionStore
{
    // ASN-02 list (Team 16): a database failure still surfaces there as before; a stored row that is not a valid
    // extension is ignored (the general deadline applies, never a longer one).
    public async ValueTask<StudentDeadlineOverride?> GetAsync(
        Guid assignmentId, string studentId, CancellationToken cancellationToken = default)
    {
        if (assignmentId == Guid.Empty || !PrincipalId.IsValid(studentId)) return null;
        await using var command = dataSource.CreateCommand("""
            SELECT due_at_utc, previous_due_at_utc, extended_by_id, extended_at_utc
            FROM assignments.deadline_overrides
            WHERE assignment_id = @assignment AND student_id = @student
            ORDER BY version DESC LIMIT 1;
            """);
        command.Parameters.AddWithValue("assignment", assignmentId);
        command.Parameters.AddWithValue("student", studentId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) return null;
        var stored = StudentDeadlineOverride.Create(
            assignmentId, studentId, reader.GetFieldValue<DateTimeOffset>(0), reader.GetFieldValue<DateTimeOffset>(1),
            reader.GetString(2), reader.GetFieldValue<DateTimeOffset>(3));
        return stored is Result<StudentDeadlineOverride, OverrideCreationError>.Success success
            ? success.Value
            : null;
    }

    // ExtendDeadlineService decides on this read, so a database that cannot answer is a Failure value, never a guess.
    public ValueTask<Result<StudentDeadlineOverride?, ExternalCallError>> TryGetAsync(
        Guid assignmentId, string studentId, CancellationToken cancellationToken = default) =>
        ExternalCall.RunAsync(() => GetAsync(assignmentId, studentId, cancellationToken));

    public async ValueTask<DeadlineSaveOutcome> SaveAsync(
        StudentDeadlineOverride deadlineOverride,
        DeadlineExtensionAuditEntry auditEntry,
        CancellationToken cancellationToken = default)
    {
        if (deadlineOverride is null || auditEntry is null)
        {
            return DeadlineSaveOutcome.Failed;
        }

        if (auditEntry.Outcome != DeadlineExtensionAuditOutcome.Success ||
            auditEntry.AssignmentId != deadlineOverride.AssignmentId ||
            !string.Equals(auditEntry.StudentId, deadlineOverride.StudentId, StringComparison.Ordinal))
        {
            return DeadlineSaveOutcome.Failed;
        }

        var saved = await ExternalCall.RunAsync(() => SaveInDatabaseAsync(deadlineOverride, auditEntry, cancellationToken));
        return saved is Result<DeadlineSaveOutcome, ExternalCallError>.Success success
            ? success.Value
            : DeadlineSaveOutcome.Failed;
    }

    private async ValueTask<DeadlineSaveOutcome> SaveInDatabaseAsync(
        StudentDeadlineOverride deadlineOverride,
        DeadlineExtensionAuditEntry auditEntry,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        string courseId;
        DateTimeOffset assignmentDue;
        await using (var locked = new NpgsqlCommand("""
            SELECT course_id, due_at_utc FROM assignments.assignments WHERE id = @assignment FOR UPDATE;
            """, connection, transaction))
        {
            locked.Parameters.AddWithValue("assignment", deadlineOverride.AssignmentId);
            await using var reader = await locked.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return DeadlineSaveOutcome.Failed;
            }

            courseId = reader.GetString(0);
            assignmentDue = reader.GetFieldValue<DateTimeOffset>(1);
        }
        if (!string.Equals(courseId, auditEntry.CourseId, StringComparison.Ordinal))
        {
            return DeadlineSaveOutcome.Failed;
        }

        var version = 0;
        DateTimeOffset? latestDue = null;
        await using (var latest = new NpgsqlCommand("""
            SELECT version, due_at_utc FROM assignments.deadline_overrides
            WHERE assignment_id = @assignment AND student_id = @student
            ORDER BY version DESC LIMIT 1;
            """, connection, transaction))
        {
            latest.Parameters.AddWithValue("assignment", deadlineOverride.AssignmentId);
            latest.Parameters.AddWithValue("student", deadlineOverride.StudentId);
            await using var reader = await latest.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                version = reader.GetInt32(0);
                latestDue = reader.GetFieldValue<DateTimeOffset>(1);
            }
        }

        var currentDue = latestDue is { } individual && individual > assignmentDue ? individual : assignmentDue;
        if (ToMicroseconds(currentDue) != ToMicroseconds(deadlineOverride.PreviousDueAtUtc))
        {
            return DeadlineSaveOutcome.Conflict;
        }

        await using (var insert = new NpgsqlCommand("""
            INSERT INTO assignments.deadline_overrides
                (assignment_id, student_id, version, due_at_utc, previous_due_at_utc, extended_by_id, extended_at_utc)
            VALUES (@assignment, @student, @version, @due, @previous, @by, @at);
            """, connection, transaction))
        {
            insert.Parameters.AddWithValue("assignment", deadlineOverride.AssignmentId);
            insert.Parameters.AddWithValue("student", deadlineOverride.StudentId);
            insert.Parameters.AddWithValue("version", version + 1);
            insert.Parameters.AddWithValue("due", deadlineOverride.DueAtUtc.ToUniversalTime());
            insert.Parameters.AddWithValue("previous", deadlineOverride.PreviousDueAtUtc.ToUniversalTime());
            insert.Parameters.AddWithValue("by", deadlineOverride.ExtendedById);
            insert.Parameters.AddWithValue("at", deadlineOverride.ExtendedAtUtc.ToUniversalTime());
            await insert.ExecuteNonQueryAsync(cancellationToken);
        }

        var draft = AssignmentAuditDrafts.DeadlineExtended(deadlineOverride, courseId);
        var context = AssignmentAuditDrafts.ContextFor(deadlineOverride, correlation.CorrelationId);
        if (draft is null || context is null)
        {
            return DeadlineSaveOutcome.Failed;
        }

        var auditResult = await transactionalAudit.WriteAsync(draft, context, transaction, cancellationToken);
        if (!auditResult.IsRecorded)
        {
            return DeadlineSaveOutcome.Failed;
        }

        await transaction.CommitAsync(cancellationToken);
        return DeadlineSaveOutcome.Saved;
    }

    private static long ToMicroseconds(DateTimeOffset value) => value.UtcTicks / 10;
}
