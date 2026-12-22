using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Redactor.Domain.Documents;
using Redactor.Domain.Requests;

namespace Redactor.Infrastructure.Persistence.Configurations;

internal sealed class DocumentConfiguration : IEntityTypeConfiguration<Document>
{
    public void Configure(EntityTypeBuilder<Document> builder)
    {
        builder.ToTable("Documents");
        builder.HasKey(d => d.Id);

        builder.Property(d => d.OriginalFileName).HasMaxLength(Document.FileNameMaxLength);
        builder.Property(d => d.StorageKey).HasMaxLength(Document.StorageKeyMaxLength).IsUnicode(false);
        builder.HasIndex(d => d.StorageKey).IsUnique();
        builder.Property(d => d.Sha256).HasMaxLength(64).IsUnicode(false).IsFixedLength();
        builder.Property(d => d.Status).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(d => d.FailureReason).HasMaxLength(Document.FailureReasonMaxLength);
        builder.Property(d => d.RowVersion).IsRowVersion();

        builder.HasIndex(d => new { d.RequestId, d.UploadedAtUtc });
        builder.HasIndex(d => d.PurgeAfterUtc);

        builder.HasOne<RecordsRequest>()
            .WithMany()
            .HasForeignKey(d => d.RequestId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<IdentityUser>()
            .WithMany()
            .HasForeignKey(d => d.UploadedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<IdentityUser>()
            .WithMany()
            .HasForeignKey(d => d.SubmittedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class DocumentTextConfiguration : IEntityTypeConfiguration<DocumentText>
{
    public void Configure(EntityTypeBuilder<DocumentText> builder)
    {
        builder.ToTable("DocumentTexts");
        builder.HasKey(t => t.DocumentId);
        builder.Property(t => t.DocumentId).ValueGeneratedNever();
        builder.Property(t => t.Text).HasColumnType("nvarchar(max)");

        builder.HasOne<Document>()
            .WithOne()
            .HasForeignKey<DocumentText>(t => t.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class DocumentPageConfiguration : IEntityTypeConfiguration<DocumentPage>
{
    public void Configure(EntityTypeBuilder<DocumentPage> builder)
    {
        builder.ToTable("DocumentPages");
        builder.HasKey(p => new { p.DocumentId, p.PageNumber });
        builder.Property(p => p.LetterBoxes).HasColumnType("varbinary(max)");

        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(p => p.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class DocumentWordConfiguration : IEntityTypeConfiguration<DocumentWord>
{
    public void Configure(EntityTypeBuilder<DocumentWord> builder)
    {
        builder.ToTable("DocumentWords");
        builder.HasKey(w => w.Id);
        builder.HasIndex(w => new { w.DocumentId, w.CharStart });

        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(w => w.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ProcessingJobConfiguration : IEntityTypeConfiguration<ProcessingJob>
{
    public void Configure(EntityTypeBuilder<ProcessingJob> builder)
    {
        builder.ToTable("ProcessingJobs");
        builder.HasKey(j => j.Id);
        builder.Property(j => j.Type).HasConversion<string>().HasMaxLength(32).IsUnicode(false);
        builder.Property(j => j.Status).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(j => j.LastError).HasMaxLength(ProcessingJob.LastErrorMaxLength);

        // The worker's claim query: due pending jobs, and running jobs whose lease ran out.
        builder.HasIndex(j => new { j.Status, j.NextAttemptAtUtc });
        builder.HasIndex(j => j.DocumentId);

        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(j => j.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
