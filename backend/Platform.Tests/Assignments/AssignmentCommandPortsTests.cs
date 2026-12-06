// ASN-04 / ASN-06 TIM 15 (member 5): ports added for the commands to work end to end, all with the Result Pattern.
//   CourseStaffDeadlineExtensionAuthorization (member 4), DevelopmentAttemptStore and
//   DevelopmentDeadlineExtensionStore (member 1, Development only), ExternalCall (the one boundary).
using Platform.Access.Contracts;
using Platform.Access.Domain.Enums;
using Platform.Access.Domain.Models;
using Platform.Api.Modules.Assignments.Commands;
using Platform.Assignments.Contracts;
using Platform.Assignments.Domain.Enums;
using Platform.Assignments.Domain.Models;
using Platform.Assignments.Domain.Results;
using Platform.Audit.Contracts;

namespace Platform.Tests.Assignments;

[TestFixture]
public sealed class AssignmentCommandPortsTests
{
    private static readonly Guid Course = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid Teacher = Guid.Parse("dddddddd-0000-0000-0000-00000000000d");
    private const string Student = "aaaaaaaa-0000-0000-0000-00000000000a";
    private static readonly DateTimeOffset Due = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    // ---- member 4: who may extend a deadline

    [Test]
    public async Task Extend_ActiveTeacherOfTheCourse_MayExtend()
    {
        var authorization = Authorization(new CourseMembership(
            Teacher, Course, CourseRole.Teacher, MembershipStatus.Active, Delegated()));

        Assert.That(await authorization.CanExtendAsync(Teacher.ToString("D"), Guid.NewGuid(), Course.ToString("D")), Is.True);
    }

    [Test]
    public async Task Extend_AssistantOnlyWithTheActionDelegated()
    {
        var plain = Authorization(new CourseMembership(
            Teacher, Course, CourseRole.Assistant, MembershipStatus.Active, Delegated()));
        var delegated = Authorization(new CourseMembership(
            Teacher, Course, CourseRole.Assistant, MembershipStatus.Active, Delegated(AssignmentCommandActions.DeadlineExtend)));

        var withoutDelegation = await plain.CanExtendAsync(Teacher.ToString("D"), Guid.NewGuid(), Course.ToString("D"));
        var withDelegation = await delegated.CanExtendAsync(Teacher.ToString("D"), Guid.NewGuid(), Course.ToString("D"));

        Assert.Multiple(() =>
        {
            Assert.That(withoutDelegation, Is.False);
            Assert.That(withDelegation, Is.True);
        });
    }

    [TestCase(CourseRole.Student, MembershipStatus.Active)]
    [TestCase(CourseRole.Teacher, MembershipStatus.Left)]
    [TestCase(CourseRole.Teacher, MembershipStatus.Suspended)]
    [TestCase(CourseRole.Unknown, MembershipStatus.Active)]
    public async Task Extend_AnyoneElse_IsDenied(CourseRole role, MembershipStatus status)
    {
        var authorization = Authorization(new CourseMembership(Teacher, Course, role, status, Delegated()));

        Assert.That(await authorization.CanExtendAsync(Teacher.ToString("D"), Guid.NewGuid(), Course.ToString("D")), Is.False);
    }

    [Test]
    public async Task Extend_MembershipOfAnotherCourseOrAccount_IsDenied()
    {
        var otherCourse = Authorization(new CourseMembership(
            Teacher, Guid.NewGuid(), CourseRole.Teacher, MembershipStatus.Active, Delegated()));
        var otherAccount = Authorization(new CourseMembership(
            Guid.NewGuid(), Course, CourseRole.Teacher, MembershipStatus.Active, Delegated()));

        var course = await otherCourse.CanExtendAsync(Teacher.ToString("D"), Guid.NewGuid(), Course.ToString("D"));
        var account = await otherAccount.CanExtendAsync(Teacher.ToString("D"), Guid.NewGuid(), Course.ToString("D"));

        Assert.Multiple(() =>
        {
            Assert.That(course, Is.False);
            Assert.That(account, Is.False);
        });
    }

    [TestCase("teacher", "10000000-0000-0000-0000-000000000001")]
    [TestCase("dddddddd-0000-0000-0000-00000000000d", "course")]
    [TestCase("00000000-0000-0000-0000-000000000000", "10000000-0000-0000-0000-000000000001")]
    public async Task Extend_InvalidIds_AreDeniedWithoutReading(string actor, string course)
    {
        var reader = new FixedMemberships(new CourseMembership(
            Teacher, Course, CourseRole.Teacher, MembershipStatus.Active, Delegated()));

        var allowed = await new CourseStaffDeadlineExtensionAuthorization(reader).CanExtendAsync(actor, Guid.NewGuid(), course);

        Assert.That(allowed, Is.False);
        Assert.That(reader.Calls, Is.Zero);
    }

    [Test]
    public async Task Extend_MembershipSourceFails_IsDenied_AsAValue()
    {
        var authorization = new CourseStaffDeadlineExtensionAuthorization(new FixedMemberships(null, fail: true));

        Assert.That(await authorization.CanExtendAsync(Teacher.ToString("D"), Guid.NewGuid(), Course.ToString("D")), Is.False);
    }

    // ---- member 1 (Development): attempt store

    [Test]
    public async Task DevelopmentAttemptStore_KeepsTheLimit_AndCountsARepeatedRequestOnce()
    {
        var store = new DevelopmentAttemptStore();
        var assignment = Guid.NewGuid();
        var key = Guid.NewGuid();

        var first = await store.TryStartAsync(assignment, Student, "rev", 2, key);
        var replay = await store.TryStartAsync(assignment, Student, "rev", 2, key);
        var second = await store.TryStartAsync(assignment, Student, "rev", 2, Guid.NewGuid());
        var third = await store.TryStartAsync(assignment, Student, "rev", 2, Guid.NewGuid());

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.TypeOf<Result<Guid, AttemptStoreError>.Success>());
            Assert.That(replay, Is.EqualTo(first));
            Assert.That(second, Is.TypeOf<Result<Guid, AttemptStoreError>.Success>().And.Not.EqualTo(first));
            Assert.That(third, Is.EqualTo(Result<Guid, AttemptStoreError>.Fail(AttemptStoreError.LimitReached)));
            Assert.That(store.CountFor(assignment, Student), Is.EqualTo(2));
        });
    }

    [TestCase("00000000-0000-0000-0000-000000000000", Student, "rev", 1)]
    [TestCase("a5500000-0000-4000-8000-000000000015", "bad id", "rev", 1)]
    [TestCase("a5500000-0000-4000-8000-000000000015", Student, " ", 1)]
    [TestCase("a5500000-0000-4000-8000-000000000015", Student, "rev", 0)]
    public async Task DevelopmentAttemptStore_InvalidRequest_IsAValue(string assignment, string student, string revision, int max)
    {
        var store = new DevelopmentAttemptStore();

        var result = await store.TryStartAsync(Guid.Parse(assignment), student, revision, max, Guid.NewGuid());

        Assert.That(result, Is.EqualTo(Result<Guid, AttemptStoreError>.Fail(AttemptStoreError.InvalidRequest)));
    }

    // ---- member 1 (Development): deadline store, both or neither (D3)

    [Test]
    public async Task DevelopmentDeadlineStore_SavesOnlyAfterTheAuditRecord_AndKeepsHistory()
    {
        var central = new FixedAuditWriter(AuditWriteResult.Recorded(Guid.NewGuid()));
        var data = new DevelopmentDeadlineData();
        var store = new DevelopmentDeadlineExtensionStore(data, central);
        var assignment = Guid.NewGuid();
        var first = Override(assignment, Due.AddDays(1), Due);
        var second = Override(assignment, Due.AddDays(2), Due.AddDays(1));

        var savedFirst = await store.SaveAsync(first, Entry(first));
        var savedSecond = await store.SaveAsync(second, Entry(second));
        var current = await store.GetAsync(assignment, Student);

        Assert.Multiple(() =>
        {
            Assert.That(savedFirst, Is.EqualTo(DeadlineSaveOutcome.Saved));
            Assert.That(savedSecond, Is.EqualTo(DeadlineSaveOutcome.Saved));
            Assert.That(current!.DueAtUtc, Is.EqualTo(Due.AddDays(2)));
            Assert.That(central.Drafts.Select(d => d.EventType),
                Is.EqualTo(new[] { AuditEventTypes.AssignmentDeadlineExtended, AuditEventTypes.AssignmentDeadlineExtended }));
        });
    }

    [Test]
    public async Task DevelopmentDeadlineStore_StalePreviousDeadline_IsAConflict_AndKeepsNothing()
    {
        var central = new FixedAuditWriter(AuditWriteResult.Recorded(Guid.NewGuid()));
        var store = new DevelopmentDeadlineExtensionStore(new DevelopmentDeadlineData(), central);
        var assignment = Guid.NewGuid();
        var first = Override(assignment, Due.AddDays(1), Due);
        var stale = Override(assignment, Due.AddDays(3), Due);

        await store.SaveAsync(first, Entry(first));
        var outcome = await store.SaveAsync(stale, Entry(stale));

        Assert.That(outcome, Is.EqualTo(DeadlineSaveOutcome.Conflict));
        Assert.That((await store.GetAsync(assignment, Student))!.DueAtUtc, Is.EqualTo(Due.AddDays(1)));
        Assert.That(central.Drafts, Has.Count.EqualTo(1), "no record for the change that was not kept");
    }

    [Test]
    public async Task DevelopmentDeadlineStore_AuditRefusedOrFailing_KeepsNothing()
    {
        var assignment = Guid.NewGuid();
        var change = Override(assignment, Due.AddDays(1), Due);
        var refused = new DevelopmentDeadlineExtensionStore(
            new DevelopmentDeadlineData(), new FixedAuditWriter(AuditWriteResult.Unavailable()));
        var failingData = new DevelopmentDeadlineData();
        var failing = new DevelopmentDeadlineExtensionStore(
            failingData, new FixedAuditWriter(AuditWriteResult.Unavailable(), fail: true));

        var refusedOutcome = await refused.SaveAsync(change, Entry(change));
        var failingOutcome = await failing.SaveAsync(change, Entry(change));
        var kept = await failing.GetAsync(assignment, Student);

        Assert.Multiple(() =>
        {
            Assert.That(refusedOutcome, Is.EqualTo(DeadlineSaveOutcome.Failed));
            Assert.That(failingOutcome, Is.EqualTo(DeadlineSaveOutcome.Failed));
            Assert.That(kept, Is.Null);
        });
    }

    // ---- the one boundary

    [Test]
    public async Task ExternalCall_TurnsAFailureIntoAValue_AndPassesTheAnswerOn()
    {
        var failed = await ExternalCall.RunAsync<int>(() => throw new InvalidOperationException("down"));
        var answered = await ExternalCall.RunAsync(() => ValueTask.FromResult(42));

        Assert.Multiple(() =>
        {
            Assert.That(failed, Is.EqualTo(Result<int, ExternalCallError>.Fail(ExternalCallError.Unavailable)));
            Assert.That(answered, Is.EqualTo(Result<int, ExternalCallError>.Ok(42)));
        });
    }

    [Test]
    public void ExternalCall_DoesNotTurnCancellationIntoAValue() =>
        Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await ExternalCall.RunAsync<int>(() => throw new OperationCanceledException()));

    private static CourseStaffDeadlineExtensionAuthorization Authorization(CourseMembership membership) =>
        new(new FixedMemberships(membership));

    private static IReadOnlySet<string> Delegated(params string[] actions) =>
        new HashSet<string>(actions, StringComparer.Ordinal);

    private static StudentDeadlineOverride Override(Guid assignment, DateTimeOffset due, DateTimeOffset previous) =>
        ((Result<StudentDeadlineOverride, OverrideCreationError>.Success)StudentDeadlineOverride.Create(
            assignment, Student, due, previous, Teacher.ToString("D"), previous)).Value;

    private static DeadlineExtensionAuditEntry Entry(StudentDeadlineOverride value) => new(
        DeadlineExtensionAuditOutcome.Success, value.AssignmentId, Course.ToString("D"), value.StudentId,
        value.PreviousDueAtUtc, value.DueAtUtc, ReasonCode: null);

    private sealed class FixedMemberships(CourseMembership? membership, bool fail = false) : IMembershipReader
    {
        public int Calls { get; private set; }

        public ValueTask<CourseMembership?> GetAsync(Guid accountId, Guid courseId, CancellationToken cancellationToken = default)
        {
            Calls++;
            return fail ? throw new InvalidOperationException("membership down") : ValueTask.FromResult(membership);
        }
    }

    private sealed class FixedAuditWriter(AuditWriteResult result, bool fail = false) : IAuditWriter
    {
        public List<AuditEventDraft> Drafts { get; } = [];

        public ValueTask<AuditWriteResult> WriteAsync(AuditEventDraft draft, CancellationToken cancellationToken = default)
        {
            if (fail)
            {
                throw new InvalidOperationException("audit down");
            }

            Drafts.Add(draft);
            return ValueTask.FromResult(result);
        }
    }
}
