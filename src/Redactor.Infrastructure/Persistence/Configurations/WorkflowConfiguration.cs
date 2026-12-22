using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Redactor.Domain.Documents;

namespace Redactor.Infrastructure.Persistence.Configurations;

internal sealed class ApprovalConfiguration : IEntityTypeConfiguration<Approval>
{
    public void Configure(EntityTypeBuilder<Approval> builder)
    {
        builder.ToTable("Approvals");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Decision).HasConversion<string>().HasMaxLength(10).IsUnicode(false);
        builder.Property(a => a.Comment).HasMaxLength(Approval.CommentMaxLength);
        builder.HasIndex(a => new { a.DocumentId, a.DecidedAtUtc });

        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(a => a.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<IdentityUser>()
            .WithMany()
            .HasForeignKey(a => a.DecidedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class DocumentExportConfiguration : IEntityTypeConfiguration<DocumentExport>
{
    public void Configure(EntityTypeBuilder<DocumentExport> builder)
    {
        builder.ToTable("DocumentExports");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.StorageKey).HasMaxLength(DocumentExport.StorageKeyMaxLength).IsUnicode(false);
        builder.HasIndex(e => e.StorageKey).IsUnique().HasFilter("[StorageKey] IS NOT NULL");
        builder.Property(e => e.Sha256).HasMaxLength(64).IsUnicode(false).IsFixedLength();
        builder.Property(e => e.Engine).HasMaxLength(DocumentExport.EngineMaxLength);
        builder.Property(e => e.VerificationReportJson).HasColumnType("nvarchar(max)");
        builder.HasIndex(e => new { e.DocumentId, e.CreatedAtUtc });

        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(e => e.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        // No cascade: SQL Server refuses two cascade paths from Documents. Deleting a document removes its
        // approvals and exports in the same statement.
        builder.HasOne<Approval>()
            .WithMany()
            .HasForeignKey(e => e.ApprovalId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<IdentityUser>()
            .WithMany()
            .HasForeignKey(e => e.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
