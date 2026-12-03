using Team21.Acc.Core.Common;

namespace Team21.Acc.Core.Courses;

/// <summary>
/// A course (ACC-01). Built only through <see cref="Create"/>, which answers a <see cref="Result{T}"/>
/// instead of throwing, so an invalid course can't exist and callers get the reason as an <see cref="Error"/>.
/// </summary>
public class Course : BaseEntity
{
    public const int MaxCodeLength = 32;
    public const int MaxNameLength = 200;
    public const int MaxDescriptionLength = 4000;

    // EF uses this when loading an existing course; Create uses it after validation.
    private Course() { }

    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public CourseStatus Status { get; private set; } = CourseStatus.Active;
    public DateTime? ArchivedAt { get; private set; }
    public Guid? ArchivedBy { get; private set; }

    /// <summary>
    /// Enrollment services must check this against the current persisted course before adding a member.
    /// Archiving does not revoke or remove existing memberships or results.
    /// </summary>
    public bool CanEnroll => Status == CourseStatus.Active && !IsDeleted;

    /// <summary>
    /// Validates and normalizes the input (trimmed, code in upper case, missing description is empty)
    /// and returns the new active course, or a Validation error naming the first rule that failed.
    /// </summary>
    /// <param name="id">A fixed id for seed and fixture data; a new id when omitted.</param>
    public static Result<Course> Create(
        string? code, string? name, string? description, Guid createdBy, Guid? id = null)
    {
        if (string.IsNullOrWhiteSpace(code))
            return Error.Validation("Course code is required.");
        if (string.IsNullOrWhiteSpace(name))
            return Error.Validation("Course name is required.");

        var normalizedCode = code.Trim().ToUpperInvariant();
        var normalizedName = name.Trim();
        var normalizedDescription = description?.Trim() ?? string.Empty;

        if (normalizedCode.Length > MaxCodeLength)
            return Error.Validation("Course code is too long.");
        if (normalizedName.Length > MaxNameLength)
            return Error.Validation("Course name is too long.");
        if (normalizedDescription.Length > MaxDescriptionLength)
            return Error.Validation("Course description is too long.");
        if (createdBy == Guid.Empty)
            return Error.Validation("A course creator is required.");
        if (id == Guid.Empty)
            return Error.Validation("A course id must not be empty.");

        var course = new Course
        {
            Code = normalizedCode,
            Name = normalizedName,
            Description = normalizedDescription,
            CreatedBy = createdBy
        };
        if (id is { } fixedId)
            course.Id = fixedId;

        return course;
    }

    /// <summary>
    /// Archives the course. Repeated archiving succeeds and keeps the original archive actor and time.
    /// A missing actor is a Validation error, a deleted course a Conflict; the course is unchanged then.
    /// </summary>
    public Result Archive(Guid archivedBy)
    {
        if (archivedBy == Guid.Empty)
            return Error.Validation("An archive actor is required.");
        if (IsDeleted)
            return Error.Conflict("A deleted course cannot be archived.");
        if (Status == CourseStatus.Archived)
            return Result.Success();

        Status = CourseStatus.Archived;
        ArchivedAt = DateTime.UtcNow;
        ArchivedBy = archivedBy;
        UpdatedBy = archivedBy;
        return Result.Success();
    }
}
