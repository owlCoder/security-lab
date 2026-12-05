namespace Platform.Assignments.Contracts;

/// <summary>Reads assignment facts for one student without applying caller authorization.</summary>
public interface IAssignmentFactsReader
{
    ValueTask<AssignmentFacts?> GetAsync(
        Guid assignmentId,
        string studentId,
        CancellationToken cancellationToken = default);
}
