using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Platform.Identity.Entities;

namespace Platform.Identity.Persistence.Configurations;

public sealed class LockoutAuditDeliveryConfiguration : IEntityTypeConfiguration<LockoutAuditDelivery>
{
    public void Configure(EntityTypeBuilder<LockoutAuditDelivery> b)
    {
        b.ToTable("lockout_audit_deliveries", "identity", t =>
        {
            t.HasCheckConstraint("ck_lockout_delivery_attempts", "attempts >= 0");
            t.HasCheckConstraint("ck_lockout_delivery_claim", "(claim_token IS NULL) = (claimed_until IS NULL)");
            t.HasCheckConstraint("ck_lockout_delivery_terminal", "acknowledged_at IS NULL OR parked_at IS NULL");
            t.HasCheckConstraint("ck_lockout_delivery_failure", "last_failure IS NULL OR last_failure IN ('unavailable', 'event_id_conflict', 'invalid_saved_facts', 'rejected')");
        });
        b.HasKey(x => x.EventId);
        b.Property(x => x.EventId).HasColumnName("event_id").ValueGeneratedNever();
        b.Property(x => x.Attempts).HasColumnName("attempts").HasDefaultValue(0);
        b.Property(x => x.NextAttemptAt).HasColumnName("next_attempt_at");
        b.Property(x => x.ClaimToken).HasColumnName("claim_token");
        b.Property(x => x.ClaimedUntil).HasColumnName("claimed_until");
        b.Property(x => x.AcknowledgedAt).HasColumnName("acknowledged_at");
        b.Property(x => x.ParkedAt).HasColumnName("parked_at");
        b.Property(x => x.LastFailure).HasColumnName("last_failure").HasMaxLength(32);
        b.HasOne<LockoutAuditOutboxEntry>().WithOne().HasForeignKey<LockoutAuditDelivery>(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.NextAttemptAt, x.EventId }).HasDatabaseName("ix_lockout_audit_due")
            .HasFilter("acknowledged_at IS NULL AND parked_at IS NULL");
    }
}
