using Npgsql;
using Platform.Assignments.Contracts;
using Platform.Assignments.Domain.Enums;
using Platform.Assignments.Domain.Models;
using Platform.Assignments.Domain.ValueObjects;

namespace Platform.Api.Modules.Assignments.Persistence;

/// <summary>
/// Read-only PostgreSQL source of facts required by Access. It calculates availability from the
/// trusted server clock and the latest individual deadline for the requested student.
/// </summary>
public sealed class PostgresAssignmentFactsReader(
    NpgsqlDataSource dataSource,
    TimeProvider timeProvider,
    IAttemptCounter attemptCounter) : IAssignmentFactsReader
{
    public async ValueTask<AssignmentFacts?> GetAsync(
        Guid assignmentId,
        string studentId,
        CancellationToken cancellationToken = default)
    {
        if (assignmentId == Guid.Empty)
            throw new ArgumentException("Assignment ID is required.", nameof(assignmentId));

        if (!PrincipalId.IsValid(studentId))
            throw new ArgumentException("Student ID is invalid.", nameof(studentId));

        await using var command = dataSource.CreateCommand("""
            SELECT a.course_id, a.published_lab_revision_id, a.available_from_utc, a.due_at_utc,
                   a.max_attempts, a.allow_start_after_deadline, a.status, o.due_at_utc
            FROM assignments.assignments a
            LEFT JOIN LATERAL (
                SELECT due_at_utc
                FROM assignments.deadline_overrides
                WHERE assignment_id = a.id AND student_id = @student
                ORDER BY version DESC
                LIMIT 1
            ) o ON TRUE
            WHERE a.id = @assignment;
            """);
        command.Parameters.AddWithValue("assignment", assignmentId);
        command.Parameters.AddWithValue("student", studentId);

        Assignment assignment;
        DateTimeOffset? individualDueAtUtc;

        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            if (!await reader.ReadAsync(cancellationToken))
                return null;

            assignment = new Assignment(
                assignmentId,
                reader.GetString(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? (DateTimeOffset?)null : reader.GetFieldValue<DateTimeOffset>(2),
                reader.GetFieldValue<DateTimeOffset>(3),
                reader.GetInt32(4),
                reader.GetBoolean(5),
                (AssignmentStatus)reader.GetInt16(6));
            individualDueAtUtc = reader.IsDBNull(7)
                ? (DateTimeOffset?)null
                : reader.GetFieldValue<DateTimeOffset>(7);
        }

        var usedAttempts = await attemptCounter.CountAsync(assignmentId, studentId, cancellationToken);

        return new AssignmentFacts(
            assignment.Id,
            assignment.CourseId,
            assignment.GetAvailability(timeProvider.GetUtcNow(), individualDueAtUtc),
            assignment.GetEffectiveDueAtUtc(individualDueAtUtc),
            assignment.MaxAttempts,
            usedAttempts);
    }
}