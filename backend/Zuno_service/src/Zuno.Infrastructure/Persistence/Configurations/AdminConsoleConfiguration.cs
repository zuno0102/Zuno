using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zuno.Domain.Entities;
using Zuno.Infrastructure.Persistence.Seed;

namespace Zuno.Infrastructure.Persistence.Configurations;

public class RenewalItemConfiguration : IEntityTypeConfiguration<RenewalItem>
{
    public void Configure(EntityTypeBuilder<RenewalItem> builder)
    {
        builder.ToTable("renewal_items", t => t.HasCheckConstraint("ck_renewal_items_repeat", "repeat BETWEEN 1 AND 3"));
        builder.Property(r => r.Name).HasMaxLength(AdminConsoleFields.NameMaxLength).IsRequired();
        builder.Property(r => r.Description).HasMaxLength(AdminConsoleFields.DescriptionMaxLength);
        builder.Property(r => r.Cost).HasMaxLength(AdminConsoleFields.CostMaxLength);
        builder.Property(r => r.Url).HasMaxLength(AdminConsoleFields.UrlMaxLength);
        builder.Property(r => r.Notes).HasMaxLength(AdminConsoleFields.NotesMaxLength);
        builder.Property(r => r.LastReminderKey).HasMaxLength(AdminConsoleFields.ReminderKeyMaxLength);

        // The daily reminder run and the list both read open items by date.
        builder.HasIndex(r => new { r.IsArchived, r.RenewsOn }).HasDatabaseName("ix_renewal_items_archived_renews_on");
    }
}

public class BannerPlanConfiguration : IEntityTypeConfiguration<BannerPlan>
{
    public void Configure(EntityTypeBuilder<BannerPlan> builder)
    {
        builder.ToTable("banner_plans", t =>
        {
            t.HasCheckConstraint("ck_banner_plans_days", "days BETWEEN 1 AND 365");
            t.HasCheckConstraint("ck_banner_plans_price", "price >= 0");
            t.HasCheckConstraint("ck_banner_plans_area", "area BETWEEN 1 AND 3");
        });
        builder.Property(p => p.Price).HasPrecision(10, 2);
        builder.Property(p => p.PlayProductId).HasMaxLength(AdminConsoleFields.ProductIdMaxLength);
        builder.Property(p => p.AppStoreProductId).HasMaxLength(AdminConsoleFields.ProductIdMaxLength);
        builder.HasData(BannerSeedData.Plans);
    }
}

public class BannerImageRulesConfiguration : IEntityTypeConfiguration<BannerImageRules>
{
    public void Configure(EntityTypeBuilder<BannerImageRules> builder)
    {
        builder.ToTable("banner_image_rules", t =>
        {
            t.HasCheckConstraint("ck_banner_image_rules_size", "width BETWEEN 100 AND 4000 AND height BETWEEN 100 AND 4000");
            t.HasCheckConstraint("ck_banner_image_rules_kb", "max_kb BETWEEN 20 AND 5000");
            t.HasCheckConstraint("ck_banner_image_rules_live", "max_live_per_area BETWEEN 1 AND 20");
        });
        builder.Property(r => r.AllowedTypes).HasMaxLength(AdminConsoleFields.AllowedTypesMaxLength).IsRequired();
        builder.HasData(BannerSeedData.Rules);
    }
}
