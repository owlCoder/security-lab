namespace Platform.Identity.Enums.Mfa;

public enum MfaOutcome
{
    Success,
    InvalidRequest,
    Unauthorized,
    AlreadyEnabled,
    EnrollmentPending,
    InvalidCode,
    Unavailable,

    /// <summary>
    /// IDN-11 (#485): the code was right, but the session could not be rotated in the same transaction, so MFA was
    /// not enabled. The caller answers <c>401 session_invalid</c> and deletes the cookie.
    /// </summary>
    SessionRotationFailed
}