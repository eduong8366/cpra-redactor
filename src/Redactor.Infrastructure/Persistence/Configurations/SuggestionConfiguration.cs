using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Redactor.Detection;
using Redactor.Detection.Rules;
using Redactor.Domain.Documents;
using Redactor.Domain.Suggestions;

namespace Redactor.Infrastructure.Persistence.Configurations;

internal sealed class SuggestionCategoryConfiguration : IEntityTypeConfiguration<SuggestionCategory>
{
    public void Configure(EntityTypeBuilder<SuggestionCategory> builder)
    {
        builder.ToTable("Categories");
        builder.HasKey(c => c.Code);
        builder.Property(c => c.Code).HasMaxLength(Suggestion.CategoryMaxLength).IsUnicode(false);
        builder.Property(c => c.DisplayName).HasMaxLength(SuggestionCategory.DisplayNameMaxLength);
        builder.Property(c => c.Layer).HasConversion<string>().HasMaxLength(10).IsUnicode(false);

        // The codes are the ones the detectors and the dataset use; a new category needs a migration.
        builder.HasData(Categories.All.Select(c => new SuggestionCategory
        {
            Code = c.Code,
            DisplayName = c.DisplayName,
            Layer = RuleEngine.CoveredCategories.Contains(c.Code) ? CategoryLayer.Both : CategoryLayer.Llm,
        }));
    }
}

internal sealed class DetectionRunConfiguration : IEntityTypeConfiguration<DetectionRun>
{
    public void Configure(EntityTypeBuilder<DetectionRun> builder)
    {
        builder.ToTable("DetectionRuns");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Kind).HasConversion<string>().HasMaxLength(10).IsUnicode(false);
        builder.Property(r => r.Version).HasMaxLength(DetectionRun.VersionMaxLength).IsUnicode(false);
        builder.HasIndex(r => r.DocumentId);

        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(r => r.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class SuggestionConfiguration : IEntityTypeConfiguration<Suggestion>
{
    public void Configure(EntityTypeBuilder<Suggestion> builder)
    {
        builder.ToTable("Suggestions");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Source).HasConversion<string>().HasMaxLength(10).IsUnicode(false);
        builder.Property(s => s.Status).HasConversion<string>().HasMaxLength(10).IsUnicode(false);
        builder.Property(s => s.CategoryCode).HasMaxLength(Suggestion.CategoryMaxLength).IsUnicode(false);
        builder.Property(s => s.DetectorId).HasMaxLength(Suggestion.DetectorMaxLength).IsUnicode(false);
        builder.Property(s => s.Reason).HasMaxLength(Suggestion.ReasonMaxLength);
        builder.Property(s => s.RowVersion).IsRowVersion();

        // "start-end,start-end": a handful of integers, read together with the row.
        builder.Property(s => s.Segments)
            .HasConversion(
                v => string.Join(',', v.Select(s => $"{s.Start}-{s.End}")),
                v => ParseSegments(v),
                new ValueComparer<IReadOnlyList<TextSpan>>(
                    (a, b) => a!.SequenceEqual(b!),
                    v => v.Aggregate(0, (h, s) => HashCode.Combine(h, s)),
                    v => v.ToList()))
            .HasMaxLength(400)
            .IsUnicode(false);

        builder.HasIndex(s => new { s.DocumentId, s.CharStart });

        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(s => s.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        // No cascade: SQL Server refuses two cascade paths from Documents. Deleting a document removes its
        // suggestions and runs in the same statement; reprocessing deletes suggestions before runs.
        builder.HasOne<DetectionRun>()
            .WithMany()
            .HasForeignKey(s => s.DetectionRunId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<SuggestionCategory>()
            .WithMany()
            .HasForeignKey(s => s.CategoryCode)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<IdentityUser>()
            .WithMany()
            .HasForeignKey(s => s.DecidedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(s => s.Regions)
            .WithOne()
            .HasForeignKey(r => r.SuggestionId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(s => s.Regions).HasField("regions");
    }

    private static List<TextSpan> ParseSegments(string value) =>
        value.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split('-'))
            .Select(p => new TextSpan(int.Parse(p[0], System.Globalization.CultureInfo.InvariantCulture), int.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture)))
            .ToList();
}

internal sealed class SuggestionRegionConfiguration : IEntityTypeConfiguration<SuggestionRegion>
{
    public void Configure(EntityTypeBuilder<SuggestionRegion> builder)
    {
        builder.ToTable("SuggestionRegions");
        builder.HasKey(r => r.Id);
        builder.HasIndex(r => r.SuggestionId);
    }
}
