using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Redactor.Domain.Audit;

namespace Redactor.Infrastructure.Persistence.Configurations;

internal sealed class AuditEventConfiguration : IEntityTypeConfiguration<AuditEvent>
{
    public void Configure(EntityTypeBuilder<AuditEvent> builder)
    {
        builder.ToTable("AuditEvents");
        builder.HasKey(e => e.Id);

        // datetime2(7) keeps the full 100 ns precision the hash was computed over.
        builder.Property(e => e.OccurredAtUtc).HasColumnType("datetime2(7)");

        // No foreign key to users: audit rows must outlive the accounts they mention.
        builder.Property(e => e.ActorUserId).HasMaxLength(450);
        builder.Property(e => e.ActorRole).HasMaxLength(AuditEvent.ActorRoleMaxLength);
        builder.Property(e => e.Action).HasMaxLength(AuditEvent.ActionMaxLength).IsUnicode(false);
        builder.Property(e => e.EntityType).HasMaxLength(AuditEvent.EntityTypeMaxLength).IsUnicode(false);
        builder.Property(e => e.EntityId).HasMaxLength(AuditEvent.EntityIdMaxLength);
        builder.Property(e => e.CorrelationId).HasMaxLength(AuditEvent.CorrelationIdMaxLength).IsUnicode(false);
        builder.Property(e => e.PrevHash).HasMaxLength(64).IsFixedLength().IsUnicode(false);
        builder.Property(e => e.Hash).HasMaxLength(64).IsFixedLength().IsUnicode(false);

        builder.HasIndex(e => e.RequestId);
        builder.HasIndex(e => e.DocumentId);
        builder.HasIndex(e => e.OccurredAtUtc);
    }
}
