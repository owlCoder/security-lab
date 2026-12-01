using Microsoft.EntityFrameworkCore;
using Team21.Acc.Core.Common;
using Team21.Acc.Core.Courses;
using Team21.Acc.Core.Interfaces;
using Team21.Acc.Infrastructure.Common;
using Team21.Acc.Infrastructure.Courses.Data;

namespace Team21.Acc.Infrastructure.Courses.Services;

/// <summary>
/// Creating and archiving courses (ACC-01). Archiving is a status change, nothing is deleted.
/// </summary>
public sealed class CourseService : ICourseService
{
    private readonly ICoursesDbContext _context;
    private readonly ICurrentActor _actor;
    private readonly ICourseAuthorization _authorization;
    private readonly IAuditTrail _audit;

    private const string CodeUniqueIndex = "IX_Courses_Code";
    private static readonly Error CodeTaken = Error.Conflict("Course code already exists.");

    public CourseService(
        ICoursesDbContext context,
        ICurrentActor actor,
        ICourseAuthorization authorization,
        IAuditTrail audit)
    {
        _context = context;
        _actor = actor;
        _authorization = authorization;
        _audit = audit;
    }

    public async Task<Result<CourseDto>> CreateAsync(
        CreateCourseRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!_actor.IsAuthenticated ||
            _actor.UserId is not Guid userId ||
            userId == Guid.Empty)
        {
            return Error.Unauthorized("Sign in first.");
        }

        if (!await _authorization.CanCreateAsync(userId, cancellationToken))
        {
            await _audit.RecordAsync("course.create", Guid.Empty, AuditOutcome.Denied, cancellationToken);
            return Error.Forbidden("Not allowed to create courses.");
        }

        // The domain validates and normalizes; a bad request comes back as a Validation error
        var created = Course.Create(request.Code, request.Name, request.Description, userId);
        if (created.IsFailure)
            return created.Error!;

        var course = created.Value!;

        // Friendly answer for the common case; the unique index still decides when two creates race
        var exists = await _context.Courses
            .AnyAsync(existing => existing.Code == course.Code, cancellationToken);

        if (exists)
            return CodeTaken;

        _context.Courses.Add(course);

        var saved = await _context.SaveChangesAsResultAsync(
            CodeTaken, CodeUniqueIndex, cancellationToken);
        if (saved.IsFailure)
            return saved.Error!;

        await _audit.RecordAsync("course.create", course.Id, AuditOutcome.Success, cancellationToken);

        return new CourseDto(
            course.Id,
            course.Code,
            course.Name,
            course.Description,
            course.Status.ToString(),
            course.CreatedAt,
            course.ArchivedAt
        );
    }

    public async Task<Result> ArchiveAsync(
        Guid courseId,
        CancellationToken cancellationToken = default)
    {
        if (!_actor.IsAuthenticated ||
            _actor.UserId is not Guid userId ||
            userId == Guid.Empty)
        {
            return Error.Unauthorized("Sign in first.");
        }

        // Same answer as a missing course, a denial must not show the course exists
        if (!await _authorization.CanArchiveAsync(
                userId, courseId, cancellationToken))
        {
            await _audit.RecordAsync("course.archive", courseId, AuditOutcome.Denied, cancellationToken);
            return Error.NotFound("Course not found.");
        }

        var course = await _context.Courses
            .SingleOrDefaultAsync(
                course => course.Id == courseId,
                cancellationToken);

        if (course is null)
            return Error.NotFound("Course not found.");

        if (course.Status == CourseStatus.Archived)
            return Result.Success();

        var archived = course.Archive(userId);
        if (archived.IsFailure)
            return archived;

        // Status is a concurrency token: a parallel archive makes this a Conflict, never an overwrite
        var saved = await _context.SaveChangesAsResultAsync(
            Error.Conflict("Course was modified concurrently. Please retry."),
            cancellationToken: cancellationToken);
        if (saved.IsFailure)
            return saved;

        await _audit.RecordAsync("course.archive", course.Id, AuditOutcome.Success, cancellationToken);

        return Result.Success();
    }
    public async Task<Result<CourseDto>> GetCourseAsync(
        Guid courseId,
        CancellationToken cancellationToken = default)
    {
        // 1. Authentication
        if (!_actor.IsAuthenticated ||
            _actor.UserId is not Guid userId ||
            userId == Guid.Empty)
        {
            return Error.Unauthorized("Sign in first.");
        }

        // 2. Authorization
        // Do not reveal whether a forbidden course exists.
        if (!await _authorization.CanViewAsync(
                userId, courseId, cancellationToken))
        {
            return Error.NotFound("Course not found.");
        }

        // 3. Read the course
        var course = await _context.Courses
            .AsNoTracking()
            .SingleOrDefaultAsync(
                c => c.Id == courseId,
                cancellationToken);

        if (course is null)
            return Error.NotFound("Course not found.");

        // 4. Return DTO
        return new CourseDto(
            course.Id,
            course.Code,
            course.Name,
            course.Description,
            course.Status.ToString(),
            course.CreatedAt,
            course.ArchivedAt
        );
    }


    public async Task<Result<IReadOnlyList<CourseDto>>> GetCoursesAsync(
        CancellationToken cancellationToken = default)
    {
        // 1. Authentication
        if (!_actor.IsAuthenticated ||
            _actor.UserId is not Guid userId ||
            userId == Guid.Empty)
        {
            return Error.Unauthorized("Sign in first.");
        }

        // 2. Read courses sorted by code
        var courses = await _context.Courses
            .AsNoTracking()
            .OrderBy(course => course.Code)
            .ToListAsync(cancellationToken);

        // 3. Include only courses the caller is allowed to view
        var visibleCourses = new List<CourseDto>();

        foreach (var course in courses)
        {
            if (!await _authorization.CanViewAsync(
                    userId, course.Id, cancellationToken))
            {
                continue;
            }

            visibleCourses.Add(new CourseDto(
                course.Id,
                course.Code,
                course.Name,
                course.Description,
                course.Status.ToString(),
                course.CreatedAt,
                course.ArchivedAt
            ));
        }

        return Result<IReadOnlyList<CourseDto>>.Success(visibleCourses);
    }
}