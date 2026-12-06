namespace Platform.Identity.Entities;

public sealed class LockoutAuditOutboxEntry
{
    public Guid EventId { get; set; }
    public Guid AccountId { get; set; }
    public Guid ServiceActorId { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public DateTimeOffset LockoutStartedAt { get; set; }
    public DateTimeOffset LockoutEnd { get; set; }
}
