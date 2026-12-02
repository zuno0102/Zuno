using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zuno.Domain.Entities;

namespace Zuno.Infrastructure.Persistence.Configurations;

public class StorePurchaseConfiguration : IEntityTypeConfiguration<StorePurchase>
{
    public void Configure(EntityTypeBuilder<StorePurchase> builder)
    {
        builder.ToTable("store_purchases");
        builder.Property(p => p.StoreTransactionId).HasMaxLength(StorePurchaseFields.TransactionIdMaxLength).IsRequired();
        builder.Property(p => p.ProductId).HasMaxLength(StorePurchaseFields.ProductIdMaxLength).IsRequired();
        builder.Property(p => p.PurchaseToken).HasMaxLength(StorePurchaseFields.PurchaseTokenMaxLength);

        // A Google refund report names the purchase by its token.
        builder.HasIndex(p => p.PurchaseToken).HasFilter("purchase_token IS NOT NULL").HasDatabaseName("ix_store_purchases_purchase_token");

        // One store receipt pays once: the same receipt sent again finds this row instead.
        builder.HasIndex(p => new { p.Channel, p.StoreTransactionId }).IsUnique()
            .HasDatabaseName("ux_store_purchases_channel_transaction");
        builder.HasIndex(p => p.OwnerUserId).HasDatabaseName("ix_store_purchases_owner");
    }
}
