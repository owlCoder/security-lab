using Platform.Assignments.Domain.Enums;

namespace Platform.Assignments.Contracts;

/// <summary>Read-only assignment facts used by other modules before they start work.</summary>
public sealed record AssignmentFacts(
    Guid AssignmentId,
    string CourseId,
    AssignmentAvailability Availability,
    DateTimeOffset EffectiveDueAtUtc,
    int MaxAttempts,
    int UsedAttempts);
