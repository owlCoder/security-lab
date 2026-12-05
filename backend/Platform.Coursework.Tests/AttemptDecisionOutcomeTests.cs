using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using Platform.Access.Contracts;
using Platform.Access.Domain.Enums;
using Platform.Access.Domain.Models;
using Platform.Api.Modules.Access;
using Platform.Api.Modules.Kt1;

namespace Platform.Coursework.Tests;

[TestFixture]
public sealed class AttemptDecisionOutcomeTests
{
    [TestCase("Denied", "ACCESS_DENIED")]
    [TestCase("PolicyError", "DECISION_UNAVAILABLE")]
    [TestCase("ProviderUnavailable", "DECISION_UNAVAILABLE")]
    [TestCase("RequestCancelled", "REQUEST_CANCELLED")]
    public async Task DecisionFailuresUseSeparateDiagnosticsAndDoNotSaveDraft(string outcome, string reason)
    {
        using var requestCancellation = new CancellationTokenSource();
        var store = new DemoStore(NullLogger<DemoStore>.Instance);
        var audit = new RecordingAudit();
        var service = new AttemptService(store, store, new DecisionDouble(outcome, requestCancellation),
            audit, TimeProvider.System, NullLogger<AttemptService>.Instance);
        const string correlation = "attempt-central-decision";

        var result = await service.Execute(DemoStore.Ana, DemoStore.DraftAttempt, new("must not persist", 1),
            correlation, requestCancellation.Token);

        Assert.That(result, Is.EqualTo(new OperationResult(404)));
        Assert.That(store.FindAttempt(DemoStore.DraftAttempt).Value!.Version, Is.EqualTo(1));
        var entry = audit.Entries.Single();
        Assert.That((entry.CorrelationId, entry.Reason), Is.EqualTo((correlation, reason)));
    }

    private sealed class RecordingAudit : ISecurityAudit
    {
        public List<SecurityEvent> Entries { get; } = [];

        public ValueTask<AuditWriteStatus> WriteAsync(SecurityEvent entry, CancellationToken ct = default)
        {
            Entries.Add(entry);
            return ValueTask.FromResult(AuditWriteStatus.Recorded);
        }
    }

    private sealed class DecisionDouble(string outcome, CancellationTokenSource requestCancellation) : IAccessDecision
    {
        public ValueTask<AccessDecision> DecideAsync(AccessRequest request, CancellationToken cancellationToken = default)
        {
            if (outcome == "RequestCancelled")
            {
                requestCancellation.Cancel();
                return ValueTask.FromCanceled<AccessDecision>(cancellationToken);
            }
            if (outcome == "ProviderUnavailable")
                return ValueTask.FromCanceled<AccessDecision>(new CancellationToken(true));

            var reason = outcome == "PolicyError" ? AccessDenialReason.PolicyError : AccessDenialReason.PolicyDenied;
            return ValueTask.FromResult(AccessDecision.Deny(reason, request.CorrelationId));
        }
    }
}
