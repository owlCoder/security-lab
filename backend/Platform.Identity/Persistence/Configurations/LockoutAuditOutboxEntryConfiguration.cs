using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Platform.Identity.Entities;

namespace Platform.Identity.Persistence.Configurations;

public sealed class LockoutAuditOutboxEntryConfiguration : IEntityTypeConfiguration<LockoutAuditOutboxEntry>
{
    public void Configure(EntityTypeBuilder<LockoutAuditOutboxEntry> b)
    {
        b.ToTable("lockout_audit_outbox", "identity", t =>
        {
            t.HasCheckConstraint("ck_lockout_audit_correlation", "correlation_id ~ '^[A-Za-z0-9._-]{1,64}$'");
            t.HasCheckConstraint("ck_lockout_audit_times", "isfinite(lockout_started_at) AND isfinite(lockout_end) AND lockout_end > lockout_started_at");
            t.HasCheckConstraint("ck_lockout_audit_ids", "event_id <> '00000000-0000-0000-0000-000000000000'::uuid AND service_actor_id <> '00000000-0000-0000-0000-000000000000'::uuid");
        });
        b.HasKey(x => x.EventId);
        b.Property(x => x.EventId).HasColumnName("event_id").ValueGeneratedNever();
        b.Property(x => x.AccountId).HasColumnName("account_id");
        b.Property(x => x.ServiceActorId).HasColumnName("service_actor_id");
        b.Property(x => x.CorrelationId).HasColumnName("correlation_id").HasMaxLength(64).IsRequired();
        b.Property(x => x.LockoutStartedAt).HasColumnName("lockout_started_at");
        b.Property(x => x.LockoutEnd).HasColumnName("lockout_end");
        b.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
    }
}
