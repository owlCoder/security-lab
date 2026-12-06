namespace Platform.Identity.Models.Audit;

/// <summary>Immutable database facts and the token of the current delivery lease.</summary>
public sealed record PendingLockoutAudit(Guid EventId, Guid AccountId, Guid ServiceActorId,
    string CorrelationId, DateTimeOffset LockoutStartedAt, DateTimeOffset LockoutEnd,
    int Attempt, Guid ClaimToken);
