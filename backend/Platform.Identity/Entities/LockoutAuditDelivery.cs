namespace Platform.Identity.Entities;

public sealed class LockoutAuditDelivery
{
    public Guid EventId { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public Guid? ClaimToken { get; set; }
    public DateTimeOffset? ClaimedUntil { get; set; }
    public DateTimeOffset? AcknowledgedAt { get; set; }
    public DateTimeOffset? ParkedAt { get; set; }
    public string? LastFailure { get; set; }
}
