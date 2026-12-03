using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zuno.Domain.Entities;

namespace Zuno.Infrastructure.Persistence.Configurations;

public class AdminActionConfiguration : IEntityTypeConfiguration<AdminAction>
{
    public void Configure(EntityTypeBuilder<AdminAction> builder)
    {
        builder.ToTable("admin_actions");
        builder.Property(a => a.AdminName).HasMaxLength(AdminActionFields.NameMaxLength).IsRequired();
        builder.Property(a => a.Area).HasMaxLength(20).IsRequired();
        builder.Property(a => a.Method).HasMaxLength(AdminActionFields.MethodMaxLength).IsRequired();
        builder.Property(a => a.Path).HasMaxLength(AdminActionFields.PathMaxLength).IsRequired();
        builder.Property(a => a.Action).HasMaxLength(AdminActionFields.ActionMaxLength).IsRequired();
        builder.Property(a => a.Target).HasMaxLength(AdminActionFields.TargetMaxLength);
        builder.Property(a => a.Ip).HasMaxLength(AdminActionFields.IpMaxLength);

        // The log is read newest first, page by page.
        builder.HasIndex(a => a.At).HasDatabaseName("ix_admin_actions_at");
    }
}

public class TwoFactorChallengeConfiguration : IEntityTypeConfiguration<TwoFactorChallenge>
{
    public void Configure(EntityTypeBuilder<TwoFactorChallenge> builder)
    {
        builder.ToTable("two_factor_challenges");
        builder.Property(c => c.TokenHash).HasMaxLength(128).IsRequired();
        builder.Property(c => c.Purpose).HasMaxLength(20).IsRequired();
        builder.Property(c => c.PendingSecret).HasMaxLength(500);

        // A burst of guesses on one ticket: only one save counts at a time.
        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasIndex(c => c.TokenHash).IsUnique().HasDatabaseName("ux_two_factor_challenges_token_hash");
    }
}

public class TwoFactorRecoveryCodeConfiguration : IEntityTypeConfiguration<TwoFactorRecoveryCode>
{
    public void Configure(EntityTypeBuilder<TwoFactorRecoveryCode> builder)
    {
        builder.ToTable("two_factor_recovery_codes");
        builder.Property(c => c.CodeHash).HasMaxLength(128).IsRequired();
        builder.HasIndex(c => c.UserId).HasDatabaseName("ix_two_factor_recovery_codes_user_id");
    }
}
