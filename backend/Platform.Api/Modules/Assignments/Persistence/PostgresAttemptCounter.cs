using Npgsql;
using Platform.Assignments.Contracts;
using Platform.Assignments.Domain.ValueObjects;

namespace Platform.Api.Modules.Assignments.Persistence;

/// <summary>Read-only view of the counter maintained atomically by <see cref="PostgresAttemptStore"/>.</summary>
public sealed class PostgresAttemptCounter(NpgsqlDataSource dataSource) : IAttemptCounter
{
    public async ValueTask<int> CountAsync(Guid assignmentId, string studentId, CancellationToken cancellationToken = default)
    {
        // Result Pattern (ASN-04 / ASN-06 TIM 15): an ID that cannot exist has no facts; nothing is thrown.
        if (assignmentId == Guid.Empty || !PrincipalId.IsValid(studentId)) return 0;
        await using var command = dataSource.CreateCommand("""
            SELECT attempts_used FROM assignments.attempt_counters
            WHERE assignment_id = @assignment AND student_id = @student;
            """);
        command.Parameters.AddWithValue("assignment", assignmentId);
        command.Parameters.AddWithValue("student", studentId);
        var result = await command.ExecuteScalarAsync(cancellationToken);
        return result is null or DBNull ? 0 : Convert.ToInt32(result);
    }
}
