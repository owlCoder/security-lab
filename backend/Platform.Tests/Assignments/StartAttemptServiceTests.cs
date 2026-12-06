
using NUnit.Framework;
using Platform.Assignments.Application;
using Platform.Assignments.Contracts;
using Platform.Assignments.Domain.Models;
using Platform.Assignments.Domain.Enums;
using Platform.Assignments.Domain.Results;
using Platform.Assignments.Infrastructure;

namespace Platform.Tests.Assignments;

[TestFixture]
public class StartAttemptServiceTests
{
    [Test]
    public async Task StartAttempt_WhenLimitReached_IsRefused()
    {
        var assignment = new Assignment(
            Guid.NewGuid(),
            "course-oib",
            "revision-1",
            null,
            DateTimeOffset.UtcNow.AddDays(1),
            2,
            scope: AssignmentScope.Course);

        var repository = new FakeAssignmentRepository(assignment);
        var attemptStore = new FakeAttemptStore(2);

        var service = new StartAttemptService(
            repository, attemptStore,
            new FakeStartAttemptAuthorization(true),
            new InMemoryGroupMembership());

        var result = await service.StartAttemptAsync(
                assignment.Id,
                "student-1",
                Guid.NewGuid());

        Assert.That(result, Is.EqualTo(Result<Guid, StartAttemptError>.Fail(StartAttemptError.AttemptLimitReached)));
    }

    [Test]
    public async Task StartAttempt_WhenLimitNotReached_Succeeds()
    {
        var assignment = new Assignment(
            Guid.NewGuid(),
            "course-oib",
            "revision-1",
            null,
            DateTimeOffset.UtcNow.AddDays(1),
            3,
            scope: AssignmentScope.Course);

        var repository = new FakeAssignmentRepository(assignment);
        var attemptStore = new FakeAttemptStore(1);

        var service = new StartAttemptService(
            repository, attemptStore,
            new FakeStartAttemptAuthorization(true),
            new InMemoryGroupMembership());

        var attemptId = Started(await service.StartAttemptAsync(
            assignment.Id,
            "student-1",
            Guid.NewGuid()));

        Assert.That(attemptId, Is.Not.EqualTo(Guid.Empty));
    }

    [Test]
    public async Task StartAttempt_WhenAssignmentNotFound_IsRefused()
    {
        var assignment = new Assignment(
            Guid.NewGuid(),
            "course-oib",
            "revision-1",
            null,
            DateTimeOffset.UtcNow.AddDays(1),
            3,
            scope: AssignmentScope.Course);

        var repository = new FakeAssignmentRepository(assignment);
        var attemptStore = new FakeAttemptStore(0);

        var service = new StartAttemptService(
            repository, attemptStore,
            new FakeStartAttemptAuthorization(true),
            new InMemoryGroupMembership());

        var result = await service.StartAttemptAsync(
                Guid.NewGuid(),
                "student-1",
                Guid.NewGuid());

        Assert.That(result, Is.EqualTo(Result<Guid, StartAttemptError>.Fail(StartAttemptError.Forbidden)));
    }

    [Test]
    public async Task StartAttempt_WhenDeadlineExpired_IsRefused()
    {
        var assignment = new Assignment(
            Guid.NewGuid(),
            "course-oib",
            "revision-1",
            null,
            DateTimeOffset.UtcNow.AddDays(-1),
            3,
            scope: AssignmentScope.Course);

        var repository = new FakeAssignmentRepository(assignment);
        var attemptStore = new FakeAttemptStore(0);

        var service = new StartAttemptService(
            repository, attemptStore,
            new FakeStartAttemptAuthorization(true),
            new InMemoryGroupMembership());

        var result = await service.StartAttemptAsync(
                assignment.Id,
                "student-1",
                Guid.NewGuid());

        Assert.That(result, Is.EqualTo(Result<Guid, StartAttemptError>.Fail(StartAttemptError.NotAvailable)));
    }

    [Test]
    public async Task StartAttempt_WhenAssignmentArchived_IsRefused()
    {
        var assignment = new Assignment(
            Guid.NewGuid(),
            "course-oib",
            "revision-1",
            null,
            DateTimeOffset.UtcNow.AddDays(1),
            3,
            scope: AssignmentScope.Course);

        assignment.Archive();

        var repository = new FakeAssignmentRepository(assignment);
        var attemptStore = new FakeAttemptStore(0);

        var service = new StartAttemptService(
            repository, attemptStore,
            new FakeStartAttemptAuthorization(true),
            new InMemoryGroupMembership());

        var result = await service.StartAttemptAsync(
                assignment.Id,
                "student-1",
                Guid.NewGuid());

        Assert.That(result, Is.EqualTo(Result<Guid, StartAttemptError>.Fail(StartAttemptError.NotAvailable)));
    }

    [Test]
    public async Task StartAttempt_WhenRequestRepeated_ReturnsSameAttempt()
    {
        var assignment = new Assignment(
            Guid.NewGuid(),
            "course-oib",
            "revision-1",
            null,
            DateTimeOffset.UtcNow.AddDays(1),
            1,
            scope: AssignmentScope.Course);

        var repository = new FakeAssignmentRepository(assignment);
        var attemptStore = new FakeAttemptStore(0);

        var service = new StartAttemptService(
            repository, attemptStore,
            new FakeStartAttemptAuthorization(true),
            new InMemoryGroupMembership());

        var requestId = Guid.NewGuid();

        var firstAttempt = Started(await service.StartAttemptAsync(
            assignment.Id, "student-1", requestId));

        var secondAttempt = Started(await service.StartAttemptAsync(
            assignment.Id, "student-1", requestId));

        Assert.That(secondAttempt, Is.EqualTo(firstAttempt));
        Assert.That(attemptStore.AttemptCount, Is.EqualTo(1));
    }

    [Test]
    public async Task StartAttempt_WhenAccessDenied_IsRefused()
    {
        var assignment = new Assignment(
            Guid.NewGuid(),
            "course-oib",
            "revision-1",
            null,
            DateTimeOffset.UtcNow.AddDays(1),
            3,
            scope: AssignmentScope.Course);

        var repository = new FakeAssignmentRepository(assignment);
        var attemptStore = new FakeAttemptStore(0);

        var service = new StartAttemptService(
            repository, attemptStore,
            new FakeStartAttemptAuthorization(false),
            new InMemoryGroupMembership());

        var result = await service.StartAttemptAsync(
                assignment.Id,
                "student-1",
                Guid.NewGuid());

        Assert.That(result, Is.EqualTo(Result<Guid, StartAttemptError>.Fail(StartAttemptError.Forbidden)));

        Assert.That(attemptStore.AttemptCount, Is.EqualTo(0));
    }

    // ASN-05: group assignment

    private const string GroupA = "group-a";
    private const string GroupB = "group-b";
    private const string Student = "student-1";

    private static Assignment CreateGroupAssignment(string groupId) =>
        new(
            Guid.NewGuid(),
            "course-oib",
            "revision-1",
            null,
            DateTimeOffset.UtcNow.AddDays(1),
            3,
            scope: AssignmentScope.Group,
            groupId: groupId);

    [Test]
    public async Task StartAttempt_GroupAssignment_WhenStudentIsGroupMember_Succeeds()
    {
        var assignment = CreateGroupAssignment(GroupA);
        var membership = new InMemoryGroupMembership();
        membership.Add("course-oib", GroupA, Student);
        var attemptStore = new FakeAttemptStore(0);

        var service = new StartAttemptService(
            new FakeAssignmentRepository(assignment),
            attemptStore,
            new FakeStartAttemptAuthorization(true),
            membership);

        var attemptId = Started(await service.StartAttemptAsync(
            assignment.Id, Student, Guid.NewGuid()));

        Assert.That(attemptId, Is.Not.EqualTo(Guid.Empty));
        Assert.That(attemptStore.AttemptCount, Is.EqualTo(1));
    }

    [Test]
    public async Task StartAttempt_GroupAssignment_WhenStudentIsInAnotherGroup_IsDeniedWithoutAttempt()
    {
        var assignment = CreateGroupAssignment(GroupA);
        var membership = new InMemoryGroupMembership();
        membership.Add("course-oib", GroupB, Student);
        var attemptStore = new FakeAttemptStore(0);

        var service = new StartAttemptService(
            new FakeAssignmentRepository(assignment),
            attemptStore,
            new FakeStartAttemptAuthorization(true),
            membership);

        var result = await service.StartAttemptAsync(
                assignment.Id, Student, Guid.NewGuid());

        Assert.That(result, Is.EqualTo(Result<Guid, StartAttemptError>.Fail(StartAttemptError.Forbidden)));
        Assert.That(attemptStore.AttemptCount, Is.EqualTo(0));
    }

    [Test]
    public async Task StartAttempt_GroupAssignment_WhenStudentIsInNoGroup_IsDenied()
    {
        var assignment = CreateGroupAssignment(GroupA);
        var attemptStore = new FakeAttemptStore(0);

        var service = new StartAttemptService(
            new FakeAssignmentRepository(assignment),
            attemptStore,
            new FakeStartAttemptAuthorization(true),
            new InMemoryGroupMembership());

        var result = await service.StartAttemptAsync(
                assignment.Id, Student, Guid.NewGuid());

        Assert.That(result, Is.EqualTo(Result<Guid, StartAttemptError>.Fail(StartAttemptError.Forbidden)));

        Assert.That(attemptStore.AttemptCount, Is.EqualTo(0));
    }

    [Test]
    public async Task StartAttempt_GroupAssignment_WhenGroupMatchesOnAnotherCourse_IsDenied()
    {
        var assignment = CreateGroupAssignment(GroupA);
        var membership = new InMemoryGroupMembership();
        membership.Add("course-other", GroupA, Student);
        var attemptStore = new FakeAttemptStore(0);

        var service = new StartAttemptService(
            new FakeAssignmentRepository(assignment),
            attemptStore,
            new FakeStartAttemptAuthorization(true),
            membership);

        var result = await service.StartAttemptAsync(
                assignment.Id, Student, Guid.NewGuid());

        Assert.That(result, Is.EqualTo(Result<Guid, StartAttemptError>.Fail(StartAttemptError.Forbidden)));

        Assert.That(attemptStore.AttemptCount, Is.EqualTo(0));
    }

    [Test]
    public async Task StartAttempt_GroupAssignment_WhenCourseAuthorizationFails_IsDeniedEvenForGroupMember()
    {
        var assignment = CreateGroupAssignment(GroupA);
        var membership = new InMemoryGroupMembership();
        membership.Add("course-oib", GroupA, Student);
        var attemptStore = new FakeAttemptStore(0);

        var service = new StartAttemptService(
            new FakeAssignmentRepository(assignment),
            attemptStore,
            new FakeStartAttemptAuthorization(false),
            membership);

        var result = await service.StartAttemptAsync(
                assignment.Id, Student, Guid.NewGuid());

        Assert.That(result, Is.EqualTo(Result<Guid, StartAttemptError>.Fail(StartAttemptError.Forbidden)));

        Assert.That(attemptStore.AttemptCount, Is.EqualTo(0));
    }

    [Test]
    public async Task StartAttempt_GroupAssignment_WhenMembershipCheckFails_IsDenied()
    {
        var assignment = CreateGroupAssignment(GroupA);
        var attemptStore = new FakeAttemptStore(0);

        var service = new StartAttemptService(
            new FakeAssignmentRepository(assignment),
            attemptStore,
            new FakeStartAttemptAuthorization(true),
            new ThrowingGroupMembership());

        var result = await service.StartAttemptAsync(
                assignment.Id, Student, Guid.NewGuid());

        Assert.That(result, Is.EqualTo(Result<Guid, StartAttemptError>.Fail(StartAttemptError.Forbidden)));
        Assert.That(attemptStore.AttemptCount, Is.EqualTo(0));
    }

    [Test]
    public async Task StartAttempt_GroupAssignment_WhenNotMemberAndExpired_DeniesBeforeRevealingAvailability()
    {
        var assignment = new Assignment(
            Guid.NewGuid(),
            "course-oib",
            "revision-1",
            null,
            DateTimeOffset.UtcNow.AddDays(-1),
            3,
            scope: AssignmentScope.Group,
            groupId: GroupA);

        var service = new StartAttemptService(
            new FakeAssignmentRepository(assignment),
            new FakeAttemptStore(0),
            new FakeStartAttemptAuthorization(true),
            new InMemoryGroupMembership());

        var result = await service.StartAttemptAsync(
                assignment.Id, Student, Guid.NewGuid());

        Assert.That(result, Is.EqualTo(Result<Guid, StartAttemptError>.Fail(StartAttemptError.Forbidden)));
    }

    [Test]
    public async Task StartAttempt_CourseAssignment_DoesNotRequireGroupMembership()
    {
        var assignment = new Assignment(
            Guid.NewGuid(),
            "course-oib",
            "revision-1",
            null,
            DateTimeOffset.UtcNow.AddDays(1),
            3,
            scope: AssignmentScope.Course);

        var service = new StartAttemptService(
            new FakeAssignmentRepository(assignment),
            new FakeAttemptStore(0),
            new FakeStartAttemptAuthorization(true),
            new ThrowingGroupMembership());

        var attemptId = Started(await service.StartAttemptAsync(
            assignment.Id, Student, Guid.NewGuid()));

        Assert.That(attemptId, Is.Not.EqualTo(Guid.Empty));
    }

    // ---- Result Pattern: failing sources are values, never exceptions

    [Test]
    public async Task StartAttempt_WhenAssignmentStorageFails_IsStorageUnavailable_WithoutAttempt()
    {
        var attemptStore = new FakeAttemptStore(0);
        var service = new StartAttemptService(
            new ThrowingAssignmentRepository(),
            attemptStore,
            new FakeStartAttemptAuthorization(true),
            new InMemoryGroupMembership());

        var result = await service.StartAttemptAsync(Guid.NewGuid(), Student, Guid.NewGuid());

        Assert.That(result, Is.EqualTo(Result<Guid, StartAttemptError>.Fail(StartAttemptError.StorageUnavailable)));
        Assert.That(attemptStore.AttemptCount, Is.EqualTo(0));
    }

    [Test]
    public async Task StartAttempt_WhenAuthorizationFails_IsForbidden()
    {
        var assignment = CreateCourseAssignment(DateTimeOffset.UtcNow.AddDays(1));
        var attemptStore = new FakeAttemptStore(0);
        var service = new StartAttemptService(
            new FakeAssignmentRepository(assignment),
            attemptStore,
            new ThrowingStartAttemptAuthorization(),
            new InMemoryGroupMembership());

        var result = await service.StartAttemptAsync(assignment.Id, Student, Guid.NewGuid());

        Assert.That(result, Is.EqualTo(Result<Guid, StartAttemptError>.Fail(StartAttemptError.Forbidden)));
        Assert.That(attemptStore.AttemptCount, Is.EqualTo(0));
    }

    [Test]
    public async Task StartAttempt_WhenAttemptStoreIsUnavailable_IsStorageUnavailable()
    {
        var assignment = CreateCourseAssignment(DateTimeOffset.UtcNow.AddDays(1));
        var service = new StartAttemptService(
            new FakeAssignmentRepository(assignment),
            new FixedAttemptStore(Result<Guid, AttemptStoreError>.Fail(AttemptStoreError.Unavailable)),
            new FakeStartAttemptAuthorization(true),
            new InMemoryGroupMembership());

        var result = await service.StartAttemptAsync(assignment.Id, Student, Guid.NewGuid());

        Assert.That(result, Is.EqualTo(Result<Guid, StartAttemptError>.Fail(StartAttemptError.StorageUnavailable)));
    }

    // ---- ASN-06: the individual deadline of this student extends only this student's start window

    [Test]
    public async Task StartAttempt_AfterGeneralDeadline_WithIndividualExtension_Succeeds()
    {
        var now = new DateTimeOffset(2030, 1, 10, 12, 0, 0, TimeSpan.Zero);
        var assignment = CreateCourseAssignment(now.AddDays(-1));
        var deadlines = new FixedDeadlineStore(Extension(assignment, Student, now.AddDays(2)));
        var attemptStore = new FakeAttemptStore(0);
        var service = new StartAttemptService(
            new FakeAssignmentRepository(assignment),
            attemptStore,
            new FakeStartAttemptAuthorization(true),
            new InMemoryGroupMembership(),
            deadlines,
            new FixedTime(now));

        Started(await service.StartAttemptAsync(assignment.Id, Student, Guid.NewGuid()));

        Assert.That(attemptStore.AttemptCount, Is.EqualTo(1));
    }

    [Test]
    public async Task StartAttempt_AfterGeneralDeadline_WithoutExtension_IsNotAvailable()
    {
        var now = new DateTimeOffset(2030, 1, 10, 12, 0, 0, TimeSpan.Zero);
        var assignment = CreateCourseAssignment(now.AddDays(-1));
        var service = new StartAttemptService(
            new FakeAssignmentRepository(assignment),
            new FakeAttemptStore(0),
            new FakeStartAttemptAuthorization(true),
            new InMemoryGroupMembership(),
            new FixedDeadlineStore(null),
            new FixedTime(now));

        var result = await service.StartAttemptAsync(assignment.Id, Student, Guid.NewGuid());

        Assert.That(result, Is.EqualTo(Result<Guid, StartAttemptError>.Fail(StartAttemptError.NotAvailable)));
    }

    [Test]
    public async Task StartAttempt_AfterGeneralDeadline_WhenDeadlineStoreFails_IsStorageUnavailable_NotAGuess()
    {
        var now = new DateTimeOffset(2030, 1, 10, 12, 0, 0, TimeSpan.Zero);
        var assignment = CreateCourseAssignment(now.AddDays(-1));
        var attemptStore = new FakeAttemptStore(0);
        var service = new StartAttemptService(
            new FakeAssignmentRepository(assignment),
            attemptStore,
            new FakeStartAttemptAuthorization(true),
            new InMemoryGroupMembership(),
            new FixedDeadlineStore(null, fail: true),
            new FixedTime(now));

        var result = await service.StartAttemptAsync(assignment.Id, Student, Guid.NewGuid());

        Assert.That(result, Is.EqualTo(Result<Guid, StartAttemptError>.Fail(StartAttemptError.StorageUnavailable)));
        Assert.That(attemptStore.AttemptCount, Is.EqualTo(0));
    }

    private static Assignment CreateCourseAssignment(DateTimeOffset due) =>
        new(Guid.NewGuid(), "course-oib", "revision-1", null, due, 3, scope: AssignmentScope.Course);

    private static StudentDeadlineOverride Extension(Assignment assignment, string student, DateTimeOffset due) =>
        ((Result<StudentDeadlineOverride, OverrideCreationError>.Success)StudentDeadlineOverride.Create(
            assignment.Id, student, due, assignment.DueAtUtc, "teacher-1", assignment.DueAtUtc)).Value;

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FixedDeadlineStore(StudentDeadlineOverride? value, bool fail = false) : IDeadlineExtensionStore
    {
        public ValueTask<StudentDeadlineOverride?> GetAsync(
            Guid assignmentId, string studentId, CancellationToken cancellationToken = default) =>
            fail ? throw new InvalidOperationException("deadline store down") : ValueTask.FromResult(value);

        public ValueTask<DeadlineSaveOutcome> SaveAsync(
            StudentDeadlineOverride deadlineOverride,
            DeadlineExtensionAuditEntry auditEntry,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(DeadlineSaveOutcome.Failed);
    }

    private sealed class FixedAttemptStore(Result<Guid, AttemptStoreError> answer) : IAttemptStore
    {
        public ValueTask<Result<Guid, AttemptStoreError>> TryStartAsync(
            Guid assignmentId, string studentId, string publishedLabRevisionId, int maxAttempts, Guid requestId,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(answer);
    }

    private sealed class ThrowingStartAttemptAuthorization : IStartAttemptAuthorization
    {
        public ValueTask<bool> CanStartAsync(
            string studentId, Guid assignmentId, string courseId, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("access decision unavailable");
    }

    private sealed class ThrowingAssignmentRepository : IAssignmentRepository
    {
        public ValueTask<Assignment?> GetByIdAsync(Guid assignmentId, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("database down");

        public ValueTask<IReadOnlyList<Assignment>> GetForCoursesAsync(
            IReadOnlyCollection<string> courseIds, CancellationToken cancellationToken = default) =>
            throw new NotImplementedException();

        public ValueTask AddAsync(Assignment assignment, CancellationToken cancellationToken = default) =>
            throw new NotImplementedException();

        public ValueTask UpdateAsync(Assignment assignment, CancellationToken cancellationToken = default) =>
            throw new NotImplementedException();
    }

    // The attempt ID of a successful start; fails the test with the error otherwise.
    private static Guid Started(Result<Guid, StartAttemptError> result)
    {
        Assert.That(result, Is.TypeOf<Result<Guid, StartAttemptError>.Success>(), result.ToString());
        return ((Result<Guid, StartAttemptError>.Success)result).Value;
    }

    private sealed class ThrowingGroupMembership : IGroupMembership
    {
        public ValueTask<bool> IsGroupMemberAsync(
            string studentId,
            string courseId,
            string groupId,
            CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Membership store unavailable.");
    }

    private sealed class FakeAssignmentRepository(
        Assignment assignment) : IAssignmentRepository
    {
        public ValueTask<Assignment?> GetByIdAsync(
            Guid assignmentId,
            CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult<Assignment?>(
                assignmentId == assignment.Id ? assignment : null);
        }

        public ValueTask<IReadOnlyList<Assignment>> GetForCoursesAsync(
            IReadOnlyCollection<string> courseIds,
            CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public ValueTask AddAsync(
            Assignment assignment,
            CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public ValueTask UpdateAsync(
            Assignment assignment,
            CancellationToken cancellationToken = default)
            => throw new NotImplementedException();
    }

    private sealed class FakeAttemptStore(
        int existingAttempts) : IAttemptStore
    {
        private int _attemptCount = existingAttempts;

        private readonly Dictionary<(Guid, string, Guid), Guid>
            _requests = new();

        public int AttemptCount => _attemptCount;

        public ValueTask<Result<Guid, AttemptStoreError>> TryStartAsync(
            Guid assignmentId,
            string studentId,
            string publishedLabRevisionId,
            int maxAttempts,
            Guid requestId,
            CancellationToken cancellationToken = default)
        {
            var key = (assignmentId, studentId, requestId);

            if (_requests.TryGetValue(key, out var existingId))
            {
                return ValueTask.FromResult(Result<Guid, AttemptStoreError>.Ok(existingId));
            }

            if (_attemptCount >= maxAttempts)
            {
                return ValueTask.FromResult(Result<Guid, AttemptStoreError>.Fail(AttemptStoreError.LimitReached));
            }

            var attemptId = Guid.NewGuid();

            _requests.Add(key, attemptId);
            _attemptCount++;

            return ValueTask.FromResult(Result<Guid, AttemptStoreError>.Ok(attemptId));
        }
    }

    private sealed class FakeStartAttemptAuthorization(bool allow)
        : IStartAttemptAuthorization
    {
        public ValueTask<bool> CanStartAsync(
            string studentId,
            Guid assignmentId,
            string courseId,
            CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult(allow);
        }
    }
}
