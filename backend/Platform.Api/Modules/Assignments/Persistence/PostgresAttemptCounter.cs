using Npgsql;
using Platform.Assignments.Contracts;
using Platform.Assignments.Domain.ValueObjects;

namespace Platform.Api.Modules.Assignments.Persistence;

/// <summary>
/// Read-only view of the counter maintained atomically by <see cref="PostgresAttemptStore"/>.
/// </summary>
public sealed class PostgresAttemptCounter(NpgsqlDataSource dataSource) : IAttemptCounter
{
    public async ValueTask<int> CountAsync(
        Guid assignmentId,
        string studentId,
        CancellationToken cancellationToken = default)
    {
        if (assignmentId == Guid.Empty)
            throw new ArgumentException("Assignment ID is required.", nameof(assignmentId));

        if (!PrincipalId.IsValid(studentId))
            throw new ArgumentException("Student ID is invalid.", nameof(studentId));

        await using var command = dataSource.CreateCommand("""
            SELECT attempts_used
            FROM assignments.attempt_counters
            WHERE assignment_id = @assignment AND student_id = @student;
            """);
        command.Parameters.AddWithValue("assignment", assignmentId);
        command.Parameters.AddWithValue("student", studentId);

        var result = await command.ExecuteScalarAsync(cancellationToken);
        return result is null or DBNull ? 0 : Convert.ToInt32(result);
    }
}
