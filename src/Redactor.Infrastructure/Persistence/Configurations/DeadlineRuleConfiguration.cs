using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Redactor.Domain.Deadlines;

namespace Redactor.Infrastructure.Persistence.Configurations;

internal sealed class DeadlineRuleConfiguration : IEntityTypeConfiguration<DeadlineRule>
{
    public void Configure(EntityTypeBuilder<DeadlineRule> builder)
    {
        builder.ToTable("DeadlineRules");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();

        builder.Property(r => r.Code).HasMaxLength(DeadlineRule.CodeMaxLength).IsUnicode(false);
        builder.HasIndex(r => r.Code).IsUnique();
        builder.HasIndex(r => r.EffectiveFrom).IsUnique();

        builder.Property(r => r.DayType).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(r => r.Citation).HasMaxLength(DeadlineRule.CitationMaxLength);
        builder.Property(r => r.Notes).HasMaxLength(DeadlineRule.NotesMaxLength);

        // Statutory rules are data that changes only with the law: a new row arrives by migration with an ADR.
        builder.HasData(DeadlineRule.Statutory);
    }
}
