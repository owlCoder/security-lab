namespace Platform.Authoring.Domain;

/// <summary>A domain rule was violated. The code is stable and machine-readable.</summary>
public sealed class DomainRuleException(string code) : Exception(code)
{
    public string Code { get; } = code;
}

/// <summary>
/// Stable, machine-readable codes of the expected business failures. Operations report them through
/// <see cref="AuthoringResult{T}"/> / <see cref="AuthoringResult"/>; nothing in the module throws for them.
/// </summary>
public static class AuthoringErrorCodes
{
    public const string InvalidId = "INVALID_ID";
    public const string InvalidTitle = "INVALID_TITLE";
    public const string InvalidGoal = "INVALID_GOAL";
    public const string InvalidLabType = "INVALID_LAB_TYPE";
    public const string InvalidName = "INVALID_NAME";
    public const string InvalidVersion = "INVALID_VERSION";
    public const string DraftNotEditable = "DRAFT_NOT_EDITABLE";
    public const string Forbidden = "FORBIDDEN";
    public const string NotFound = "NOT_FOUND";
    public const string Conflict = "CONFLICT";
    public const string LaboratoryNotFound = "LABORATORY_NOT_FOUND";
    public const string InvalidStepSequence = "INVALID_STEP_SEQUENCE";
    public const string InvalidStepTitle = "INVALID_STEP_TITLE";
    public const string InvalidStepInstruction = "INVALID_STEP_INSTRUCTION";
}