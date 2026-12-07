namespace Platform.Authoring.Domain;

/// <summary>
/// The editable content of a laboratory draft. Immutable and always valid:
/// the only way to obtain an instance is <see cref="Create"/>, and the setters are private,
/// so neither object initialisers nor <c>with</c> expressions can bypass validation.
/// Because it is immutable, copying it (draft edit, template copy) can never leak a change
/// into another draft, a template, or an earlier snapshot (AUT-01, AUT-06, REV-03).
/// </summary>
public sealed record LabContent
{
    public const int MaxTitleLength = 120;
    public const int MaxGoalLength = 2000;

    public string Title { get; private init; } = "";
    public string Goal { get; private init; } = "";
    public LabType Type { get; private init; }

    private readonly LabStep[] _steps = Array.Empty<LabStep>();
    public IReadOnlyList<LabStep> Steps => Array.AsReadOnly(_steps);

    private LabContent() { }

    private LabContent(string title, string goal, LabType type, LabStep[] steps)
    {
        Title = title;
        Goal = goal;
        Type = type;
        _steps = steps;
    }

    /// <summary>
    /// A draft may be incomplete (empty goal); completeness is checked at publication (REV-02, AUT-03).
    /// </summary>
    /// <returns>The content, or a failure with INVALID_TITLE, INVALID_GOAL, INVALID_LAB_TYPE, or INVALID_STEP_SEQUENCE.</returns>
    public static AuthoringResult<LabContent> Create(
        string? title,
        string? goal,
        LabType type,
        IEnumerable<LabStep>? steps = null)
    {
        var cleanTitle = title?.Trim() ?? "";
        if (cleanTitle.Length == 0 || cleanTitle.Length > MaxTitleLength || cleanTitle.Any(char.IsControl))
            return new AuthoringResult<LabContent>.Failure(AuthoringErrorCodes.InvalidTitle);

        var cleanGoal = goal?.Trim() ?? "";
        if (cleanGoal.Length > MaxGoalLength || cleanGoal.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')))
            return new AuthoringResult<LabContent>.Failure(AuthoringErrorCodes.InvalidGoal);

        if (!Enum.IsDefined(type))
            return new AuthoringResult<LabContent>.Failure(AuthoringErrorCodes.InvalidLabType);

        var stepList = steps?.ToArray() ?? Array.Empty<LabStep>();

        if (stepList.Any(step => step is null))
            return new AuthoringResult<LabContent>.Failure(AuthoringErrorCodes.InvalidStepSequence);

        var orderedSteps = stepList
            .OrderBy(step => step.SequenceOrder)
            .ToArray();

        for (int i = 0; i < orderedSteps.Length; i++)
        {
            if (orderedSteps[i].SequenceOrder != i + 1)
                return new AuthoringResult<LabContent>.Failure(AuthoringErrorCodes.InvalidStepSequence);
        }

        return new AuthoringResult<LabContent>.Success(
            new LabContent(cleanTitle, cleanGoal, type, orderedSteps));
    }
}