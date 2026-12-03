using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Team21.Acc.Core.Common;
using Team21.Acc.Core.Courses;
using Team21.Acc.Infrastructure.Common;
using Team21.Acc.Infrastructure.Courses.Configurations;
using Team21.Acc.Infrastructure.Courses.Data;

namespace Team21.Acc.Tests.Courses;

public class CoursePersistenceTests
{
    private SqliteConnection _connection = null!;
    private DbContextOptions<CoursesDbContext> _options = null!;

    [SetUp]
    public async Task CreateDatabase()
    {
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await _connection.OpenAsync();
        _options = new DbContextOptionsBuilder<CoursesDbContext>().UseSqlite(_connection).Options;
        await using var db = NewContext();
        await db.Database.EnsureCreatedAsync();
    }

    [TearDown]
    public async Task CloseDatabase() => await _connection.DisposeAsync();

    [Test]
    public async Task ArchiveRoundTripKeepsCourseVisibleAndCreationMetadataUnchanged()
    {
        var original = await InsertCourse();
        var actor = Guid.NewGuid();
        await using (var db = NewContext())
        {
            var course = await db.Courses.SingleAsync();
            Assert.That(course.Archive(actor).IsSuccess, Is.True);
            await db.SaveChangesAsync();
        }

        await using var check = NewContext();
        var stored = await check.Courses.SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(stored.Id, Is.EqualTo(original.Id));
            Assert.That(stored.Code, Is.EqualTo(original.Code));
            Assert.That(stored.Name, Is.EqualTo(original.Name));
            Assert.That(stored.Description, Is.EqualTo(original.Description));
            Assert.That(stored.CreatedAt, Is.EqualTo(original.CreatedAt));
            Assert.That(stored.CreatedBy, Is.EqualTo(original.CreatedBy));
            Assert.That(stored.Status, Is.EqualTo(CourseStatus.Archived));
            Assert.That(stored.CanEnroll, Is.False);
            Assert.That(stored.IsDeleted, Is.False);
            Assert.That(stored.ArchivedBy, Is.EqualTo(actor));
            Assert.That(stored.ArchivedAt!.Value.Kind, Is.EqualTo(DateTimeKind.Utc));
            Assert.That(stored.UpdatedAt, Is.Not.Null);
        });
        Assert.That(stored.Archive(Guid.NewGuid()).IsSuccess, Is.True);
        Assert.That(await check.SaveChangesAsync(), Is.Zero);
        Assert.That(await check.Courses.IgnoreQueryFilters().CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task StaleArchiveCannotOverwriteFirstArchiveActor()
    {
        await InsertCourse();
        await using var first = NewContext();
        await using var second = NewContext();
        var a = await first.Courses.SingleAsync();
        var b = await second.Courses.SingleAsync();
        var firstActor = Guid.NewGuid();
        Assert.That(a.Archive(firstActor).IsSuccess, Is.True);
        await first.SaveChangesAsync();
        Assert.That(b.Archive(Guid.NewGuid()).IsSuccess, Is.True);

        var result = await CourseDatabaseResult.ExecuteAsync(() => second.SaveChangesAsync());
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CourseDatabaseResult.ConcurrentChange));
        await using var check = NewContext();
        Assert.That((await check.Courses.SingleAsync()).ArchivedBy, Is.EqualTo(firstActor));
    }

    [TestCase("Code", "")]
    [TestCase("Code", "   ")]
    [TestCase("Code", null)]
    [TestCase("Code", "lowercase")]
    [TestCase("Name", "")]
    [TestCase("Name", "   ")]
    [TestCase("Name", null)]
    [TestCase("Description", null)]
    [TestCase("Status", null)]
    [TestCase("Status", "Unknown")]
    [TestCase("Status", "Archived")]
    [TestCase("CreatedBy", "00000000-0000-0000-0000-000000000000")]
    [TestCase("ArchivedBy", "00000000-0000-0000-0000-000000000001")]
    public async Task DatabaseRejectsInvalidDataEvenWhenDomainIsBypassed(string column, string? value)
    {
        await InsertCourse();
        await using var db = NewContext();
        var parameter = new SqliteParameter("value", SqliteType.Text) { Value = (object?)value ?? DBNull.Value };
        var sql = UpdateColumnSql(column);
        Assert.That(sql.IsSuccess, Is.True);
        var result = await CourseDatabaseResult.ExecuteAsync(() =>
            db.Database.ExecuteSqlRawAsync(sql.Value!, parameter));
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CourseDatabaseResult.InvalidData));
    }

    [TestCase("Code", Course.MaxCodeLength)]
    [TestCase("Name", Course.MaxNameLength)]
    [TestCase("Description", Course.MaxDescriptionLength)]
    public async Task DatabaseRejectsOverlongText(string column, int limit)
    {
        await InsertCourse();
        await using var db = NewContext();
        var sql = UpdateColumnSql(column);
        Assert.That(sql.IsSuccess, Is.True);
        var result = await CourseDatabaseResult.ExecuteAsync(() => db.Database.ExecuteSqlRawAsync(
            sql.Value!, new string('X', limit + 1)));
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CourseDatabaseResult.InvalidData));
    }

    [Test]
    public async Task ArchivedCourseMustKeepItsArchiveMetadata()
    {
        var course = await InsertCourse();
        await using var db = NewContext();
        db.Attach(course);
        Assert.That(course.Archive(Guid.NewGuid()).IsSuccess, Is.True);
        await db.SaveChangesAsync();

        var missingTime = await CourseDatabaseResult.ExecuteAsync(() => db.Database.ExecuteSqlRawAsync(
            "UPDATE \"Courses\" SET \"ArchivedAt\" = NULL"));
        var missingActor = await CourseDatabaseResult.ExecuteAsync(() => db.Database.ExecuteSqlRawAsync(
            "UPDATE \"Courses\" SET \"ArchivedBy\" = '00000000-0000-0000-0000-000000000000'"));
        Assert.Multiple(() =>
        {
            Assert.That(missingTime.IsFailure, Is.True);
            Assert.That(missingTime.Error, Is.EqualTo(CourseDatabaseResult.InvalidData));
            Assert.That(missingActor.IsFailure, Is.True);
            Assert.That(missingActor.Error, Is.EqualTo(CourseDatabaseResult.InvalidData));
        });
    }

    [Test]
    public async Task SameNameIsAllowedButDuplicateIdentityIsRejected()
    {
        var original = await InsertCourse();
        await using var db = NewContext();
        db.Courses.Add(TestCourses.New("OIB-OTHER", original.Name, null, Guid.NewGuid()));
        await db.SaveChangesAsync();
        db.Courses.Add(TestCourses.New("OTHER", "Other", null, Guid.NewGuid(), original.Id));
        var result = await CourseDatabaseResult.ExecuteAsync(() => db.SaveChangesAsync());
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CourseDatabaseResult.DuplicateData));
    }

    [Test]
    public async Task ArchivedCourseStillReservesItsCode()
    {
        var original = await InsertCourse();
        await using var db = NewContext();
        db.Attach(original);
        Assert.That(original.Archive(Guid.NewGuid()).IsSuccess, Is.True);
        await db.SaveChangesAsync();
        db.ClearChangeTracker();
        db.Courses.Add(TestCourses.New(original.Code.ToLowerInvariant(), "Other", null, Guid.NewGuid()));
        var result = await CourseDatabaseResult.ExecuteAsync(() => db.SaveChangesAsync());
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CourseDatabaseResult.DuplicateData));
    }

    [Test]
    public async Task SampleDataIsRepeatableAndNeverOverwritesExistingOrDeletedCourses()
    {
        await using var db = NewContext();
        Assert.That((await CourseDevelopmentSeed.SeedAsync(db, "Testing")).IsSuccess, Is.True);
        var sample = await db.Courses.FirstAsync(course => course.Status == CourseStatus.Active);
        Assert.That(sample.Archive(Guid.NewGuid()).IsSuccess, Is.True);
        sample.IsDeleted = true;
        await db.SaveChangesAsync();
        var archivedBy = sample.ArchivedBy;
        db.ClearChangeTracker();

        Assert.That((await CourseDevelopmentSeed.SeedAsync(db, "Testing")).IsSuccess, Is.True);
        Assert.That(await db.Courses.IgnoreQueryFilters().CountAsync(), Is.EqualTo(3));
        Assert.That(await db.Courses.CountAsync(), Is.EqualTo(2));
        var kept = await db.Courses.IgnoreQueryFilters().SingleAsync(course => course.Id == sample.Id);
        Assert.That(kept.ArchivedBy, Is.EqualTo(archivedBy));
        Assert.That(kept.IsDeleted, Is.True);
    }

    [TestCase("Production")]
    [TestCase("Staging")]
    [TestCase("")]
    public async Task SampleDataIsRejectedOutsideDevelopmentAndTesting(string environment)
    {
        await using var db = NewContext();
        var result = await CourseDevelopmentSeed.SeedAsync(db, environment);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error!.Type, Is.EqualTo(ErrorType.Forbidden));
        Assert.That(await db.Courses.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task SampleDataReturnsFailureWhenDatabaseCannotBeRead()
    {
        await using var db = NewContext();
        await db.Database.ExecuteSqlRawAsync("DROP TABLE \"Courses\"");

        var result = await CourseDevelopmentSeed.SeedAsync(db, "Testing");

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(Error.Internal("Course sample data could not be initialized.")));
    }

    [Test]
    public async Task SampleDataReturnsFailureWhenDatabaseRejectsWrites()
    {
        await using var db = NewContext();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER RejectSampleInsert BEFORE INSERT ON "Courses"
            BEGIN
                SELECT RAISE(ABORT, 'sample writes unavailable');
            END;
            """);

        var result = await CourseDevelopmentSeed.SeedAsync(db, "Testing");

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(Error.Internal("Course sample data could not be initialized.")));
        Assert.That(await db.Courses.CountAsync(), Is.Zero);
        Assert.That(db.ChangeTracker.Entries<Course>().Any(entry => entry.State == EntityState.Added), Is.False);

        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER RejectSampleInsert");
        var retried = await CourseDevelopmentSeed.SeedAsync(db, "Testing");
        Assert.That(retried.IsSuccess, Is.True);
        Assert.That(await db.Courses.CountAsync(), Is.EqualTo(3));
    }

    [Test]
    public async Task SampleDataReturnsFailureWhenCanceled()
    {
        await using var db = NewContext();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var result = await CourseDevelopmentSeed.SeedAsync(db, "Testing", cancellation.Token);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(Error.Internal("Course sample initialization was canceled.")));
        Assert.That(await db.Courses.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task SampleDataReturnsFailureWhenContextBecomesUnavailableDuringCleanup()
    {
        var options = new DbContextOptionsBuilder<CoursesDbContext>(_options)
            .AddInterceptors(new DisposeContextOnSaveFailure()).Options;
        await using var db = new CoursesDbContext(options);
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER RejectSampleInsert BEFORE INSERT ON "Courses"
            BEGIN
                SELECT RAISE(ABORT, 'sample writes unavailable');
            END;
            """);

        var result = await CourseDevelopmentSeed.SeedAsync(db, "Testing");

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(Error.Internal(
            "Course sample cleanup failed. Use a new database context before retrying.")));
        await using var check = NewContext();
        Assert.That(await check.Courses.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task ArchivePreservesRelatedHistoryAndRestrictForeignKeyProtectsIt()
    {
        // A test-only record stands in for a future history entity, not an implementation of ACC-02/ATT.
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        var historyOptions = new DbContextOptionsBuilder<HistoryContext>().UseSqlite(connection).Options;
        var course = TestCourses.New("OIB", "OIB", "Istorijski rezultati", Guid.NewGuid());
        var historyId = Guid.NewGuid();
        await using (var seed = new HistoryContext(historyOptions))
        {
            await seed.Database.EnsureCreatedAsync();
            seed.Courses.Add(course);
            seed.History.Add(new HistoryRecord { Id = historyId, CourseId = course.Id, Payload = "Score=8;Revision=1" });
            await seed.SaveChangesAsync();
        }

        var options = new DbContextOptionsBuilder<CoursesDbContext>().UseSqlite(connection).Options;
        await using (var db = new CoursesDbContext(options))
        {
            var loaded = await db.Courses.SingleAsync();
            Assert.That(loaded.Archive(Guid.NewGuid()).IsSuccess, Is.True);
            await db.SaveChangesAsync();
        }

        await using var check = new HistoryContext(historyOptions);
        var history = await check.History.SingleAsync();
        Assert.That((history.Id, history.CourseId, history.Payload),
            Is.EqualTo((historyId, course.Id, "Score=8;Revision=1")));
        Assert.That((await check.Courses.SingleAsync()).CanEnroll, Is.False);
        var deleted = await CourseDatabaseResult.ExecuteAsync(() =>
            check.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"Courses\" WHERE \"Id\" = {course.Id}"));
        Assert.That(deleted.IsFailure, Is.True);
        Assert.That(deleted.Error, Is.EqualTo(CourseDatabaseResult.RelatedData));
        Assert.That(await check.History.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public void PostgreSqlMigrationMatchesModelAndOnlyAddsCourses()
    {
        var options = new DbContextOptionsBuilder<CoursesDbContext>();
        options.UseTeamNpgsql("Host=localhost;Database=unused;Username=unused", CoursesDbContext.SchemaName);
        using var db = new CoursesDbContext(options.Options);
        Assert.That(db.Database.HasPendingModelChanges(), Is.False);
        var sql = db.GetService<IMigrator>().GenerateScript();
        Assert.That(sql, Does.Contain("CREATE TABLE courses.\"Courses\""));
        Assert.That(sql, Does.Contain("CK_Courses_ArchiveMetadata"));
        Assert.That(sql, Does.Contain("CREATE INDEX"));
        Assert.That(sql, Does.Not.Contain("DROP TABLE").And.Not.Contain("DELETE FROM"));
        Assert.That(db.Model.GetEntityTypes().Select(type => type.ClrType), Is.EqualTo(new[] { typeof(Course) }));
    }

    private CoursesDbContext NewContext() => new(_options);

    private async Task<Course> InsertCourse()
    {
        await using var db = NewContext();
        var course = TestCourses.New("OIB", "OIB", "Sačuvani podaci", Guid.NewGuid());
        db.Courses.Add(course);
        await db.SaveChangesAsync();
        return course;
    }

    private static Result<string> UpdateColumnSql(string column) => column switch
    {
        "Code" => "UPDATE \"Courses\" SET \"Code\" = {0}",
        "Name" => "UPDATE \"Courses\" SET \"Name\" = {0}",
        "Description" => "UPDATE \"Courses\" SET \"Description\" = {0}",
        "Status" => "UPDATE \"Courses\" SET \"Status\" = {0}",
        "CreatedBy" => "UPDATE \"Courses\" SET \"CreatedBy\" = {0}",
        "ArchivedBy" => "UPDATE \"Courses\" SET \"ArchivedBy\" = {0}",
        _ => Error.Validation("Unsupported course column.")
    };

    private sealed class HistoryRecord
    {
        public Guid Id { get; set; }
        public Guid CourseId { get; set; }
        public string Payload { get; set; } = string.Empty;
    }

    private sealed class DisposeContextOnSaveFailure : SaveChangesInterceptor
    {
        public override Task SaveChangesFailedAsync(
            DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
        {
            eventData.Context?.Dispose();
            return Task.CompletedTask;
        }
    }

    private sealed class HistoryContext(DbContextOptions<HistoryContext> options) : TeamDbContextBase(options)
    {
        protected override string Schema => CoursesDbContext.SchemaName;
        public DbSet<Course> Courses => Set<Course>();
        public DbSet<HistoryRecord> History => Set<HistoryRecord>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.ApplyConfiguration(new CourseConfiguration());
            modelBuilder.Entity<HistoryRecord>().HasOne<Course>().WithMany()
                .HasForeignKey(record => record.CourseId).OnDelete(DeleteBehavior.Restrict);
        }
    }
}
