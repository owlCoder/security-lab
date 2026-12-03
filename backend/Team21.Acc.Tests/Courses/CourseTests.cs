using Team21.Acc.Core.Common;
using Team21.Acc.Core.Courses;

namespace Team21.Acc.Tests.Courses;

public class CourseTests
{
    [Test]
    public void NewCourseHasStableIdentityAndAllowsEnrollment()
    {
        var actor = Guid.NewGuid();
        var result = Course.Create(" oib-2026 ", "  OIB  ", "  Vežbe  ", actor);

        Assert.That(result.IsSuccess, Is.True);
        var course = result.Value!;
        Assert.Multiple(() =>
        {
            Assert.That(course.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(course.Code, Is.EqualTo("OIB-2026"));
            Assert.That(course.Name, Is.EqualTo("OIB"));
            Assert.That(course.Description, Is.EqualTo("Vežbe"));
            Assert.That(course.CreatedBy, Is.EqualTo(actor));
            Assert.That(course.Status, Is.EqualTo(CourseStatus.Active));
            Assert.That(course.CanEnroll, Is.True);
            Assert.That(course.ArchivedAt, Is.Null);
            Assert.That(course.ArchivedBy, Is.Null);
        });
    }

    [Test]
    public void FixedIdIsKept()
    {
        var id = Guid.NewGuid();
        var created = Course.Create("OIB", "OIB", null, Guid.NewGuid(), id);
        Assert.That(created.IsSuccess, Is.True);
        Assert.That(created.Value!.Id, Is.EqualTo(id));
        AssertValidation(Course.Create("OIB", "OIB", null, Guid.NewGuid(), Guid.Empty), "A course id must not be empty.");
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" \t\n")]
    public void EmptyNameIsRejected(string? name) =>
        AssertValidation(Course.Create("OIB", name, null, Guid.NewGuid()), "Course name is required.");

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" \t\n")]
    public void EmptyCodeIsRejected(string? code) =>
        AssertValidation(Course.Create(code, "OIB", null, Guid.NewGuid()), "Course code is required.");

    [Test]
    public void LengthLimitsAreEnforced()
    {
        Assert.That(Course.Create(new string('C', Course.MaxCodeLength), new string('n', Course.MaxNameLength),
            new string('d', Course.MaxDescriptionLength), Guid.NewGuid()).IsSuccess, Is.True);
        AssertValidation(Course.Create("OIB", new string('n', Course.MaxNameLength + 1), null, Guid.NewGuid()),
            "Course name is too long.");
        AssertValidation(Course.Create("OIB", "OIB", new string('d', Course.MaxDescriptionLength + 1), Guid.NewGuid()),
            "Course description is too long.");
        AssertValidation(Course.Create(new string('C', Course.MaxCodeLength + 1), "OIB", null, Guid.NewGuid()),
            "Course code is too long.");
    }

    [Test]
    public void DescriptionIsOptional()
    {
        var created = Course.Create("OIB", "OIB", null, Guid.NewGuid());
        Assert.That(created.IsSuccess, Is.True);
        Assert.That(created.Value!.Description, Is.Empty);
    }

    [Test]
    public void CreatorAndArchiveActorAreRequired()
    {
        AssertValidation(Course.Create("OIB", "OIB", null, Guid.Empty), "A course creator is required.");

        var course = TestCourses.New("OIB", "OIB", null, Guid.NewGuid());
        var archived = course.Archive(Guid.Empty);

        Assert.That(archived.IsFailure, Is.True);
        Assert.That(archived.Error!.Type, Is.EqualTo(ErrorType.Validation));
        Assert.That(course.Status, Is.EqualTo(CourseStatus.Active));
        Assert.That(course.CanEnroll, Is.True);
    }

    [Test]
    public void ArchiveDisallowsNewEnrollmentAndPreservesCourseData()
    {
        var course = TestCourses.New("OIB", "OIB", "Istorija", Guid.NewGuid());
        var original = (course.Id, course.Code, course.Name, course.Description, course.CreatedBy, course.CreatedAt);
        var actor = Guid.NewGuid();
        var before = DateTime.UtcNow;

        var result = course.Archive(actor);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(course.ArchivedAt, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(course.Status, Is.EqualTo(CourseStatus.Archived));
            Assert.That(course.CanEnroll, Is.False);
            Assert.That(course.IsDeleted, Is.False);
            Assert.That(course.DeletedAt, Is.Null);
            Assert.That(course.DeletedBy, Is.Null);
            Assert.That(course.ArchivedAt, Is.GreaterThanOrEqualTo(before));
            Assert.That(course.ArchivedAt!.Value.Kind, Is.EqualTo(DateTimeKind.Utc));
            Assert.That(course.ArchivedBy, Is.EqualTo(actor));
            Assert.That(course.UpdatedBy, Is.EqualTo(actor));
            Assert.That((course.Id, course.Code, course.Name, course.Description, course.CreatedBy, course.CreatedAt),
                Is.EqualTo(original));
        });
    }

    [Test]
    public void RepeatedArchiveKeepsOriginalActorAndTime()
    {
        var course = TestCourses.New("OIB", "OIB", null, Guid.NewGuid());
        Assert.That(course.Archive(Guid.NewGuid()).IsSuccess, Is.True);
        var original = (course.ArchivedAt, course.ArchivedBy, course.UpdatedBy);

        var again = course.Archive(Guid.NewGuid());

        Assert.That(again.IsSuccess, Is.True);
        Assert.That((course.ArchivedAt, course.ArchivedBy, course.UpdatedBy), Is.EqualTo(original));
    }

    [Test]
    public void SoftDeletedCourseDoesNotAllowEnrollmentOrArchiving()
    {
        var course = TestCourses.New("OIB", "OIB", null, Guid.NewGuid());
        course.IsDeleted = true;

        var result = course.Archive(Guid.NewGuid());

        Assert.That(course.CanEnroll, Is.False);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error!.Type, Is.EqualTo(ErrorType.Conflict));
        Assert.That(course.Status, Is.EqualTo(CourseStatus.Active));
    }

    private static void AssertValidation(Result<Course> result, string message)
    {
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error!.Type, Is.EqualTo(ErrorType.Validation));
        Assert.That(result.Error.Message, Is.EqualTo(message));
    }
}
