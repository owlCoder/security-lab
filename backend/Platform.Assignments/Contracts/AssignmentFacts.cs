using Platform.Assignments.Domain.Enums;

namespace Platform.Assignments.Contracts;

/// <summary>
/// Read-only assignment facts used by Access. Values are calculated on the server for one student.
/// </summary>
public sealed record AssignmentFacts(
    Guid AssignmentId,
    string CourseId,
    AssignmentAvailability Availability,
    DateTimeOffset EffectiveDueAtUtc,
    int MaxAttempts,
    int UsedAttempts);