using System.Data.Common;
using Npgsql;
using Platform.Api.Modules.Assignments.Commands;
using Platform.Api.Modules.Assignments.Persistence;
using Platform.Assignments.Contracts;
using Platform.Assignments.Domain.Enums;
using Platform.Assignments.Domain.Models;
using Platform.Assignments.Domain.Results;
using Platform.Audit.Application;
using Platform.Audit.Contracts;
using Testcontainers.PostgreSql;

namespace Platform.Tests.Assignments;

// ASN-04 / ASN-06, Stela: PostgreSQL coverage for storage, atomic attempt limits and individual deadlines.
[TestFixture]
[Category("AssignmentsPostgres")]
[NonParallelizable]
public sealed class StelaAssignmentStoragePostgresTests
{
    private readonly PostgreSqlContainer database = new PostgreSqlBuilder("postgres:17-alpine")
        .WithDatabase("assignments_tests")
        .WithUsername("assignments_tests")
        .WithPassword(Guid.NewGuid().ToString("N"))
        .Build();

    private NpgsqlDataSource dataSource = null!;
    private PostgresAssignmentRepository repository = null!;
    private PostgresAttemptStore attempts = null!;
    private PostgresAttemptCounter counter = null!;

    private const string Course = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa";
    private const string Student = "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb";
    private const string Teacher = "cccccccc-cccc-cccc-cccc-cccccccccccc";

    [OneTimeSetUp]
    public async Task StartDatabase()
    {
        await database.StartAsync();
        await AssignmentsDatabase.MigrateAsync(database.GetConnectionString());
        dataSource = NpgsqlDataSource.Create(database.GetConnectionString());
        repository = new PostgresAssignmentRepository(dataSource);
        attempts = new PostgresAttemptStore(dataSource, TimeProvider.System);
        counter = new PostgresAttemptCounter(dataSource);
    }

    [OneTimeTearDown]
    public async Task StopDatabase()
    {
        await dataSource.DisposeAsync();
        await database.DisposeAsync();
    }

    [Test]
    public async Task Repository_round_trips_a_group_assignment()
    {
        var assignment = NewAssignment(scope: AssignmentScope.Group, groupId: "dddddddd-dddd-dddd-dddd-dddddddddddd");
        await repository.AddAsync(assignment);

        var stored = await repository.GetByIdAsync(assignment.Id);

        Assert.Multiple(() =>
        {
            Assert.That(stored, Is.Not.Null);
            Assert.That(stored!.Scope, Is.EqualTo(AssignmentScope.Group));
            Assert.That(stored.GroupId, Is.EqualTo(assignment.GroupId));
            Assert.That(stored.MaxAttempts, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task Attempts_are_idempotent_and_never_exceed_the_limit()
    {
        var assignment = NewAssignment(maxAttempts: 2);
        await repository.AddAsync(assignment);
        var request = Guid.NewGuid();

        var first = await attempts.TryStartAsync(assignment.Id, Student, assignment.PublishedLabRevisionId, 2, request);
        var retry = await attempts.TryStartAsync(assignment.Id, Student, assignment.PublishedLabRevisionId, 2, request);
        var second = await attempts.TryStartAsync(assignment.Id, Student, assignment.PublishedLabRevisionId, 2, Guid.NewGuid());
        var aboveLimit = await attempts.TryStartAsync(assignment.Id, Student, assignment.PublishedLabRevisionId, 2, Guid.NewGuid());
        var used = await counter.CountAsync(assignment.Id, Student);

        Assert.That(first, Is.TypeOf<Result<Guid, AttemptStoreError>.Success>());
        Assert.Multiple(() =>
        {
            Assert.That(retry, Is.EqualTo(first));
            Assert.That(second, Is.TypeOf<Result<Guid, AttemptStoreError>.Success>().And.Not.EqualTo(first));
            Assert.That(aboveLimit, Is.EqualTo(Result<Guid, AttemptStoreError>.Fail(AttemptStoreError.LimitReached)));
            Assert.That(used, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task Concurrent_attempt_requests_never_exceed_the_limit()
    {
        var assignment = NewAssignment(maxAttempts: 3);
        await repository.AddAsync(assignment);

        var started = await Task.WhenAll(Enumerable.Range(0, 20).Select(async _ =>
            await attempts.TryStartAsync(
                assignment.Id, Student, assignment.PublishedLabRevisionId, 3, Guid.NewGuid())));
        var used = await counter.CountAsync(assignment.Id, Student);
        var startedIds = started.OfType<Result<Guid, AttemptStoreError>.Success>().Select(success => success.Value).ToList();
        var distinctStarted = startedIds.Distinct().Count();

        Assert.Multiple(() =>
        {
            Assert.That(startedIds, Has.Count.EqualTo(3));
            Assert.That(started.Except(started.OfType<Result<Guid, AttemptStoreError>.Success>()),
                Has.All.EqualTo(Result<Guid, AttemptStoreError>.Fail(AttemptStoreError.LimitReached)));
            Assert.That(distinctStarted, Is.EqualTo(3));
            Assert.That(used, Is.EqualTo(3));
        });
    }

    // Result Pattern: invalid input and a database that cannot answer are values, nothing is created.
    [Test]
    public async Task Attempt_store_answers_invalid_input_and_a_broken_database_with_a_value()
    {
        var assignment = NewAssignment(maxAttempts: 1);
        await repository.AddAsync(assignment);
        await using var broken = NpgsqlDataSource.Create(
            new NpgsqlConnectionStringBuilder(database.GetConnectionString()) { Database = "missing_" + Guid.NewGuid().ToString("N") }
                .ConnectionString);

        var invalid = await attempts.TryStartAsync(assignment.Id, "bad id", assignment.PublishedLabRevisionId, 1, Guid.NewGuid());
        var unavailable = await new PostgresAttemptStore(broken, TimeProvider.System)
            .TryStartAsync(assignment.Id, Student, assignment.PublishedLabRevisionId, 1, Guid.NewGuid());
        IDeadlineExtensionStore deadlines = new PostgresDeadlineExtensionStore(
            broken, new RecordingTransactionalAudit(), new FixedCorrelation());
        var read = await deadlines.TryGetAsync(assignment.Id, Student);
        var used = await counter.CountAsync(assignment.Id, Student);

        Assert.Multiple(() =>
        {
            Assert.That(invalid, Is.EqualTo(Result<Guid, AttemptStoreError>.Fail(AttemptStoreError.InvalidRequest)));
            Assert.That(unavailable, Is.EqualTo(Result<Guid, AttemptStoreError>.Fail(AttemptStoreError.Unavailable)));
            Assert.That(read, Is.EqualTo(Result<StudentDeadlineOverride?, ExternalCallError>.Fail(ExternalCallError.Unavailable)));
            Assert.That(used, Is.Zero);
        });
    }

    [Test]
    public async Task Deadline_extension_keeps_history_and_rejects_a_stale_previous_deadline()
    {
        var assignment = NewAssignment();
        await repository.AddAsync(assignment);
        var store = new PostgresDeadlineExtensionStore(dataSource, new RecordingTransactionalAudit(), new FixedCorrelation());
        var firstDue = assignment.DueAtUtc.AddDays(2);
        var first = Override(assignment, assignment.DueAtUtc, firstDue);

        var saved = await store.SaveAsync(first, Entry(assignment, assignment.DueAtUtc, firstDue));
        var stored = await store.GetAsync(assignment.Id, Student);
        var conflict = await store.SaveAsync(
            Override(assignment, assignment.DueAtUtc, firstDue.AddDays(1)),
            Entry(assignment, assignment.DueAtUtc, firstDue.AddDays(1)));

        Assert.Multiple(() =>
        {
            Assert.That(saved, Is.EqualTo(DeadlineSaveOutcome.Saved));
            Assert.That(stored!.DueAtUtc, Is.EqualTo(firstDue));
            Assert.That(conflict, Is.EqualTo(DeadlineSaveOutcome.Conflict));
        });
    }

    [Test]
    public async Task Facts_reader_uses_the_student_deadline_and_started_attempt_count()
    {
        var assignment = NewAssignment(maxAttempts: 3);
        await repository.AddAsync(assignment);
        await attempts.TryStartAsync(assignment.Id, Student, assignment.PublishedLabRevisionId, 3, Guid.NewGuid());
        var newDue = assignment.DueAtUtc.AddDays(1);
        var store = new PostgresDeadlineExtensionStore(dataSource, new RecordingTransactionalAudit(), new FixedCorrelation());
        var saved = await store.SaveAsync(
            Override(assignment, assignment.DueAtUtc, newDue), Entry(assignment, assignment.DueAtUtc, newDue));
        var reader = new PostgresAssignmentFactsReader(dataSource, new FixedTime(assignment.DueAtUtc.AddHours(1)), counter);

        var facts = await reader.GetAsync(assignment.Id, Student);

        Assert.Multiple(() =>
        {
            Assert.That(saved, Is.EqualTo(DeadlineSaveOutcome.Saved));
            Assert.That(facts, Is.Not.Null);
            Assert.That(facts!.EffectiveDueAtUtc, Is.EqualTo(newDue));
            Assert.That(facts.Availability, Is.EqualTo(AssignmentAvailability.Available));
            Assert.That(facts.UsedAttempts, Is.EqualTo(1));
        });
    }

    private static Assignment NewAssignment(
        int maxAttempts = 2,
        AssignmentScope scope = AssignmentScope.Course,
        string? groupId = null) =>
        new(Guid.NewGuid(), Course, "revision-demo", null, RoundToMicroseconds(DateTimeOffset.UtcNow.AddDays(7)), maxAttempts, scope,
            groupId: groupId);

    private static DateTimeOffset RoundToMicroseconds(DateTimeOffset value) =>
        new((value.UtcTicks / 10) * 10, TimeSpan.Zero);

    private static StudentDeadlineOverride Override(Assignment assignment, DateTimeOffset previous, DateTimeOffset due)
    {
        var created = StudentDeadlineOverride.Create(assignment.Id, Student, due, previous, Teacher, DateTimeOffset.UtcNow);
        return created is Result<StudentDeadlineOverride, OverrideCreationError>.Success success
            ? success.Value
            : throw new InvalidOperationException("Test deadline override must be valid.");
    }

    private static DeadlineExtensionAuditEntry Entry(Assignment assignment, DateTimeOffset previous, DateTimeOffset due) =>
        new(DeadlineExtensionAuditOutcome.Success, assignment.Id, assignment.CourseId, Student, previous, due, null);

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FixedCorrelation : ICorrelationContext
    {
        public string? CorrelationId => "asn-storage-test";
    }

    private sealed class RecordingTransactionalAudit : ITransactionalAuditWriter
    {
        public ValueTask<AuditWriteResult> WriteAsync(
            AuditEventDraft draft, AuditContext context, DbTransaction transaction,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(AuditWriteResult.Recorded(Guid.NewGuid()));
    }
}
