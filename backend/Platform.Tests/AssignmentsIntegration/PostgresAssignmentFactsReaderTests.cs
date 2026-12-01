using Npgsql;
using Platform.Api.Modules.Assignments.Persistence;
using Platform.Assignments.Domain.Enums;
using Platform.Assignments.Domain.Models;

namespace Platform.Tests.AssignmentsIntegration;

[TestFixture]
[Category("AssignmentsPostgres")]
[NonParallelizable]
public sealed class PostgresAssignmentFactsReaderTests
{
    private const string Course = "c0c0c0c0-0000-4000-8000-000000000015";
    private const string Student = "22222222-2222-2222-2222-222222222222";

    private AssignmentsTestDatabase _database = null!;
    private NpgsqlDataSource _dataSource = null!;
    private PostgresAssignmentRepository _repository = null!;
    private PostgresAttemptStore _attempts = null!;

    [OneTimeSetUp]
    public async Task OneTimeSetUp()
    {
        _database = await AssignmentsTestDatabase.CreateAsync();
        _dataSource = NpgsqlDataSource.Create(_database.ConnectionString);
        _repository = new PostgresAssignmentRepository(_dataSource);
        _attempts = new PostgresAttemptStore(_dataSource, TimeProvider.System);
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown()
    {
        if (_dataSource is not null)
            await _dataSource.DisposeAsync();

        if (_database is not null)
            await _database.DisposeAsync();
    }

    [Test]
    public async Task Facts_UseTheLatestIndividualDeadlineAndTrustedServerTime()
    {
        var due = new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
        var assignment = await AddAssignmentAsync(due, maxAttempts: 3);
        var individualDue = due.AddHours(2);
        await AddOverrideAsync(assignment.Id, individualDue, due);
        var reader = new PostgresAssignmentFactsReader(
            _dataSource,
            new FixedTimeProvider(due.AddHours(1)),
            new PostgresAttemptCounter(_dataSource));

        var facts = await reader.GetAsync(assignment.Id, Student);

        Assert.That(facts, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(facts!.CourseId, Is.EqualTo(Course));
            Assert.That(facts.EffectiveDueAtUtc, Is.EqualTo(individualDue));
            Assert.That(facts.Availability, Is.EqualTo(AssignmentAvailability.Available));
            Assert.That(facts.MaxAttempts, Is.EqualTo(3));
        });
    }

    [Test]
    public async Task Facts_AtTheAssignmentDeadline_AreStillAvailable()
    {
        var due = new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
        var assignment = await AddAssignmentAsync(due, maxAttempts: 1);
        var reader = new PostgresAssignmentFactsReader(_dataSource, new FixedTimeProvider(due), new PostgresAttemptCounter(_dataSource));

        var facts = await reader.GetAsync(assignment.Id, Student);

        Assert.That(facts!.Availability, Is.EqualTo(AssignmentAvailability.Available));
    }

    [Test]
    public async Task Facts_UnknownAssignment_ReturnsNull()
    {
        var reader = new PostgresAssignmentFactsReader(_dataSource, TimeProvider.System, new PostgresAttemptCounter(_dataSource));
        Assert.That(await reader.GetAsync(Guid.NewGuid(), Student), Is.Null);
    }

    [Test]
    public async Task Counter_ReturnsZeroWithoutACounterRow_AndStartedAttemptCountOtherwise()
    {
        var assignment = await AddAssignmentAsync(DateTimeOffset.UtcNow.AddDays(1), maxAttempts: 3);
        var counter = new PostgresAttemptCounter(_dataSource);

        Assert.That(await counter.CountAsync(assignment.Id, Student), Is.Zero);

        await _attempts.TryStartAsync(assignment.Id, Student, assignment.PublishedLabRevisionId, assignment.MaxAttempts, Guid.NewGuid());
        await _attempts.TryStartAsync(assignment.Id, Student, assignment.PublishedLabRevisionId, assignment.MaxAttempts, Guid.NewGuid());

        Assert.That(await counter.CountAsync(assignment.Id, Student), Is.EqualTo(2));
    }

    [Test]
    public void Readers_RejectInvalidKeys()
    {
        var facts = new PostgresAssignmentFactsReader(_dataSource, TimeProvider.System, new PostgresAttemptCounter(_dataSource));
        var counter = new PostgresAttemptCounter(_dataSource);

        Assert.Multiple(() =>
        {
            Assert.ThrowsAsync<ArgumentException>(async () => await facts.GetAsync(Guid.Empty, Student));
            Assert.ThrowsAsync<ArgumentException>(async () => await counter.CountAsync(Guid.Empty, Student));
            Assert.ThrowsAsync<ArgumentException>(async () => await counter.CountAsync(Guid.NewGuid(), "invalid student"));
        });
    }

    [Test]
    public async Task Facts_ReportUsedAttempts_ZeroWithoutRow_AndStartedCountOtherwise()
    {
        var due = DateTimeOffset.UtcNow.AddDays(1);
        var assignment = await AddAssignmentAsync(due, maxAttempts: 3);
        var reader = new PostgresAssignmentFactsReader(_dataSource, TimeProvider.System, new PostgresAttemptCounter(_dataSource));

        var before = await reader.GetAsync(assignment.Id, Student);
        Assert.That(before!.UsedAttempts, Is.Zero);

        await _attempts.TryStartAsync(assignment.Id, Student, assignment.PublishedLabRevisionId, assignment.MaxAttempts, Guid.NewGuid());
        await _attempts.TryStartAsync(assignment.Id, Student, assignment.PublishedLabRevisionId, assignment.MaxAttempts, Guid.NewGuid());

        var after = await reader.GetAsync(assignment.Id, Student);
        Assert.Multiple(() =>
        {
            Assert.That(after!.UsedAttempts, Is.EqualTo(2));
            Assert.That(after.MaxAttempts, Is.EqualTo(3));
        });
    }

    [Test]
    public async Task Readers_WhenDatabaseIsUnavailable_PropagateErrorInsteadOfReturningZero()
    {
        await using var brokenDataSource = NpgsqlDataSource.Create(
            "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=2;Command Timeout=2");
        var counter = new PostgresAttemptCounter(brokenDataSource);
        var facts = new PostgresAssignmentFactsReader(brokenDataSource, TimeProvider.System, counter);

        Assert.Multiple(() =>
        {
            Assert.CatchAsync<Exception>(async () => await counter.CountAsync(Guid.NewGuid(), Student));
            Assert.CatchAsync<Exception>(async () => await facts.GetAsync(Guid.NewGuid(), Student));
        });
    }
    private async Task<Assignment> AddAssignmentAsync(DateTimeOffset dueAtUtc, int maxAttempts)
    {
        var assignment = new Assignment(Guid.NewGuid(), Course, "revision-15", null, dueAtUtc, maxAttempts);
        await _repository.AddAsync(assignment);
        return assignment;
    }

    private async Task AddOverrideAsync(Guid assignmentId, DateTimeOffset dueAtUtc, DateTimeOffset previousDueAtUtc)
    {
        await using var command = _dataSource.CreateCommand("""
            INSERT INTO assignments.deadline_overrides
                (assignment_id, student_id, version, due_at_utc, previous_due_at_utc, extended_by_id, extended_at_utc)
            VALUES (@assignment, @student, 1, @due, @previous, @teacher, @extendedAt);
            """);
        command.Parameters.AddWithValue("assignment", assignmentId);
        command.Parameters.AddWithValue("student", Student);
        command.Parameters.AddWithValue("due", dueAtUtc);
        command.Parameters.AddWithValue("previous", previousDueAtUtc);
        command.Parameters.AddWithValue("teacher", "11111111-1111-1111-1111-111111111111");
        command.Parameters.AddWithValue("extendedAt", DateTimeOffset.UtcNow);
        await command.ExecuteNonQueryAsync();
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
