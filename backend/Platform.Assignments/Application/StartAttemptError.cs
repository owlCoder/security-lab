namespace Platform.Assignments.Application;

// ASN-04 TIM 15
// Why StartAttemptService did not start an attempt. Returned as a value (Result Pattern), never thrown.
public enum StartAttemptError
{
    /// <summary>Unknown assignment, empty student, not allowed to start, or not in the assignment's group.
    /// Always the same error, so a guessed ID reveals nothing (SEC-01).</summary>
    Forbidden = 1,

    /// <summary>Not started yet, expired (ASN-03) or archived (REV-04).</summary>
    NotAvailable = 2,

    /// <summary>Every allowed attempt is used; nothing was created (ASN-04).</summary>
    AttemptLimitReached = 3,

    /// <summary>The assignment or attempt storage could not answer; nothing was created.</summary>
    StorageUnavailable = 4
}

// Stable reason codes for callers that pass the outcome on as text (GuardedStartAttemptService, ASN-07).
// Same format as reasonCode in the Audit catalog: ^[a-z][a-z0-9_]{0,31}$
public static class StartAttemptReasonCodes
{
    public const string AccessDenied = "access_denied";
    public const string AssignmentUnavailable = "assignment_unavailable";
    public const string AttemptLimitReached = "attempt_limit_reached";
    public const string StorageUnavailable = "storage_unavailable";

    public static string For(StartAttemptError error) => error switch
    {
        StartAttemptError.NotAvailable => AssignmentUnavailable,
        StartAttemptError.AttemptLimitReached => AttemptLimitReached,
        StartAttemptError.StorageUnavailable => StorageUnavailable,
        _ => AccessDenied
    };
}
