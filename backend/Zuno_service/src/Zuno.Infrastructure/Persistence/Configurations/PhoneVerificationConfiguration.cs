using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zuno.Domain.Entities;

namespace Zuno.Infrastructure.Persistence.Configurations;

public class PhoneVerificationConfiguration : IEntityTypeConfiguration<PhoneVerification>
{
    public void Configure(EntityTypeBuilder<PhoneVerification> builder)
    {
        builder.ToTable("phone_verifications");

        builder.Property(v => v.OwnerKey).HasMaxLength(PhoneVerificationFields.OwnerKeyMaxLength).IsRequired();
        builder.Property(v => v.Phone).HasMaxLength(PhoneVerificationFields.PhoneLength).IsRequired();
        builder.Property(v => v.CodeHash).HasMaxLength(PhoneVerificationFields.CodeHashMaxLength);

        // Postgres's own row version: of a burst of guesses against one code, only one save wins,
        // so a burst gets no more tries than one guess at a time.
        builder.Property<uint>("xmin").IsRowVersion();

        // One row per owner and number, so two sends at once can't make two codes.
        builder.HasIndex(v => new { v.OwnerKey, v.Phone }).IsUnique().HasDatabaseName("ux_phone_verifications_owner_phone");

        // The per-number hourly limit reads every owner's rows for a number.
        builder.HasIndex(v => v.Phone).HasDatabaseName("ix_phone_verifications_phone");
    }
}

public class SmsSendConfiguration : IEntityTypeConfiguration<SmsSend>
{
    public void Configure(EntityTypeBuilder<SmsSend> builder)
    {
        builder.ToTable("sms_sends");
        builder.HasIndex(s => s.SentAt).HasDatabaseName("ix_sms_sends_sent_at");
    }
}
