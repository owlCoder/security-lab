using Microsoft.EntityFrameworkCore;
using Team21.Acc.Core.Common;
using Team21.Acc.Core.Courses;

namespace Team21.Acc.Infrastructure.Courses.Data;

/// <summary>Opt-in sample data. Never called automatically by migrations or application startup.</summary>
public static class CourseDevelopmentSeed
{
    private const string SampleActorId = "00000000-0000-0000-0000-000000000001";

    /// <summary>
    /// Adds the missing sample courses. Outside Development and Testing it answers Forbidden and writes nothing.
    /// </summary>
    public static async Task<Result> SeedAsync(
        ICoursesDbContext context, string environmentName, CancellationToken cancellationToken = default)
    {
        if (environmentName is not ("Development" or "Testing"))
            return Error.Forbidden("Sample courses are allowed only in Development or Testing.");

        if (cancellationToken.IsCancellationRequested)
            return Error.Internal("Course sample initialization was canceled.");
        if (!Guid.TryParse(SampleActorId, out var sampleActor))
            return Error.Validation("The sample course creator id is invalid.");

        var definitions = new[]
        {
            Sample(sampleActor, "21000000-0000-0000-0000-000000000001", "OIB-2026", "Osnove informacione bezbednosti",
                "Laboratorijske vežbe: kontrola pristupa i analiza bezbednosnih događaja."),
            Sample(sampleActor, "21000000-0000-0000-0000-000000000002", "WEB-2026", "Bezbednost veb aplikacija",
                "Razvojni kurs za proveru autorizacije i validacije ulaza."),
            Sample(sampleActor, "21000000-0000-0000-0000-000000000003", "OIB-2025", "OIB — prethodna generacija",
                "Arhivirani testni kurs; postojeća istorija ostaje dostupna.", archived: true)
        };

        var samples = new List<Course>(definitions.Length);
        foreach (var definition in definitions)
        {
            if (definition.IsFailure)
                return definition.Error!;
            samples.Add(definition.Value!);
        }

        var addedSamples = new List<Course>();
        try
        {
            var ids = samples.Select(course => course.Id).ToArray();
            // Include soft-deleted samples: seeding must never recreate or overwrite existing records.
            var existing = await context.Courses.IgnoreQueryFilters()
                .Where(course => ids.Contains(course.Id))
                .Select(course => course.Id).ToListAsync(cancellationToken);

            addedSamples.AddRange(samples.Where(course => !existing.Contains(course.Id)));
            context.Courses.AddRange(addedSamples);
            await context.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (OperationCanceledException)
        {
            var cleanup = DiscardPendingSamples(context, addedSamples);
            if (cleanup.IsFailure)
                return cleanup;
            return Error.Internal("Course sample initialization was canceled.");
        }
        catch (Exception)
        {
            var cleanup = DiscardPendingSamples(context, addedSamples);
            if (cleanup.IsFailure)
                return cleanup;
            return Error.Internal("Course sample data could not be initialized.");
        }
    }

    private static Result DiscardPendingSamples(ICoursesDbContext context, List<Course> samples)
    {
        try
        {
            if (samples.Count == 0)
                return Result.Success();

            foreach (var entry in context.ChangeTracker.Entries<Course>()
                         .Where(entry => entry.State == EntityState.Added && samples.Contains(entry.Entity)).ToArray())
            {
                entry.State = EntityState.Detached;
            }
            return Result.Success();
        }
        catch (Exception)
        {
            return Error.Internal("Course sample cleanup failed. Use a new database context before retrying.");
        }
    }

    private static Result<Course> Sample(Guid sampleActor, string id, string code, string name, string description, bool archived = false)
    {
        if (!Guid.TryParse(id, out var sampleId))
            return Error.Validation("The sample course id is invalid.");

        var created = Course.Create(code, name, description, sampleActor, sampleId);
        if (created.IsFailure || !archived)
            return created;

        var course = created.Value!;
        var archivedResult = course.Archive(sampleActor);
        return archivedResult.IsSuccess ? course : archivedResult.Error!;
    }
}
