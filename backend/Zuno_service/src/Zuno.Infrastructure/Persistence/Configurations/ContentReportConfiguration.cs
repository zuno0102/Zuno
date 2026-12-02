using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zuno.Domain.Entities;

namespace Zuno.Infrastructure.Persistence.Configurations;

public class ContentReportConfiguration : IEntityTypeConfiguration<ContentReport>
{
    public void Configure(EntityTypeBuilder<ContentReport> builder)
    {
        builder.ToTable("content_reports");

        builder.Property(r => r.Details).HasMaxLength(ContentReportFields.DetailsMaxLength);
        builder.Property(r => r.ResolutionNote).HasMaxLength(ContentReportFields.ResolutionNoteMaxLength);

        // One report per person and thing: reporting again changes nothing.
        builder.HasIndex(r => new { r.ReporterUserId, r.Area, r.ContentType, r.ContentId })
            .IsUnique()
            .HasDatabaseName("ux_content_reports_reporter_content");

        // The Super Admin's list (by status, newest first) and the daily limit per reporter.
        builder.HasIndex(r => new { r.Status, r.CreatedAt }).HasDatabaseName("ix_content_reports_status_created");
        builder.HasIndex(r => new { r.ReporterUserId, r.CreatedAt }).HasDatabaseName("ix_content_reports_reporter_created");
    }
}

public class UserBlockConfiguration : IEntityTypeConfiguration<UserBlock>
{
    public void Configure(EntityTypeBuilder<UserBlock> builder)
    {
        builder.ToTable("user_blocks");

        builder.HasIndex(b => new { b.BlockerUserId, b.BlockedUserId })
            .IsUnique()
            .HasDatabaseName("ux_user_blocks_blocker_blocked");

        // "Did they block me?", asked before every message.
        builder.HasIndex(b => b.BlockedUserId).HasDatabaseName("ix_user_blocks_blocked");
    }
}
