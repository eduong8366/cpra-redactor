using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Redactor.Domain.Deadlines;
using Redactor.Domain.Requests;

namespace Redactor.Infrastructure.Persistence.Configurations;

internal sealed class RecordsRequestConfiguration : IEntityTypeConfiguration<RecordsRequest>
{
    public void Configure(EntityTypeBuilder<RecordsRequest> builder)
    {
        builder.ToTable("RecordsRequests");
        builder.HasKey(r => r.Id);

        builder.Property(r => r.RequestNumber).HasMaxLength(RecordsRequest.RequestNumberMaxLength).IsUnicode(false);
        builder.HasIndex(r => r.RequestNumber).IsUnique();

        builder.Property(r => r.Description).HasMaxLength(RecordsRequest.DescriptionMaxLength);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.HasIndex(r => new { r.Status, r.ReceivedDate });

        builder.Property(r => r.ExtensionReason).HasConversion<string>().HasMaxLength(32).IsUnicode(false);
        builder.HasIndex(r => new { r.Status, r.DueDate });
        builder.HasOne<DeadlineRule>()
            .WithMany()
            .HasForeignKey(r => r.DeadlineRuleId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(r => r.RowVersion).IsRowVersion();

        builder.HasOne<IdentityUser>()
            .WithMany()
            .HasForeignKey(r => r.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
