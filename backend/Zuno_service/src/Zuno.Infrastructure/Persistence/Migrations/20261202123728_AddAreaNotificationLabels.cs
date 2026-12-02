using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Zuno.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAreaNotificationLabels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "display_labels",
                columns: new[] { "id", "code", "created_by", "created_date", "detail", "group", "icon_name", "is_deleted", "label", "modified_by", "modified_date", "short_label", "sort_order", "status", "tone" },
                values: new object[,]
                {
                    { new Guid("187882e2-97cd-9f29-9c0b-b50c3788fff3"), "MarketplaceOrderPlaced", null, new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "NotificationKind", "shopping_bag_outlined", false, "Marketplace order", null, null, null, 36, (short)1, null },
                    { new Guid("2f5aa298-5d35-abf2-2d2d-54a40a658085"), "RentalCancelledByCustomer", null, new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "NotificationKind", "event_busy_outlined", false, "Rent booking cancelled", null, null, null, 33, (short)1, null },
                    { new Guid("54e8e152-4a3b-f4b7-7f56-68a5313a4bf8"), "RentalMessage", null, new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "NotificationKind", "chat_bubble_outline", false, "Rent message", null, null, null, 35, (short)1, null },
                    { new Guid("6129de4e-6cc5-1851-c388-c94b39877600"), "MarketplaceB2BAnswered", null, new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "NotificationKind", "mark_email_read_outlined", false, "B2B request answered", null, null, null, 40, (short)1, null },
                    { new Guid("676ad768-0852-9580-9c9e-2ce91fed986c"), "MarketplaceB2BRequested", null, new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "NotificationKind", "storefront_outlined", false, "B2B request", null, null, null, 39, (short)1, null },
                    { new Guid("bbe89d23-41be-445a-c603-4950a7407487"), "RentalAdvancePaid", null, new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "NotificationKind", "payments_outlined", false, "Rent advance paid", null, null, null, 32, (short)1, null },
                    { new Guid("bd0cc5a0-8414-f052-fce8-0e2d9db0d6e9"), "RentalOrderUpdated", null, new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "NotificationKind", "local_shipping_outlined", false, "Rent order updated", null, null, null, 34, (short)1, null },
                    { new Guid("e6496cb1-5bea-22b4-a32b-cf0ca410172a"), "MarketplaceOrderUpdated", null, new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "NotificationKind", "local_shipping_outlined", false, "Marketplace order updated", null, null, null, 37, (short)1, null },
                    { new Guid("fb776e89-9f64-f3db-2d38-0fa4ac8c50d1"), "MarketplaceOrderCancelled", null, new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "NotificationKind", "cancel_outlined", false, "Marketplace order cancelled", null, null, null, 38, (short)1, null },
                    { new Guid("fbab4dc2-e190-0b78-3398-f8f924bdcc5c"), "RentalBooked", null, new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "NotificationKind", "inventory_2_outlined", false, "Rent booking", null, null, null, 31, (short)1, null }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "display_labels",
                keyColumn: "id",
                keyValue: new Guid("187882e2-97cd-9f29-9c0b-b50c3788fff3"));

            migrationBuilder.DeleteData(
                table: "display_labels",
                keyColumn: "id",
                keyValue: new Guid("2f5aa298-5d35-abf2-2d2d-54a40a658085"));

            migrationBuilder.DeleteData(
                table: "display_labels",
                keyColumn: "id",
                keyValue: new Guid("54e8e152-4a3b-f4b7-7f56-68a5313a4bf8"));

            migrationBuilder.DeleteData(
                table: "display_labels",
                keyColumn: "id",
                keyValue: new Guid("6129de4e-6cc5-1851-c388-c94b39877600"));

            migrationBuilder.DeleteData(
                table: "display_labels",
                keyColumn: "id",
                keyValue: new Guid("676ad768-0852-9580-9c9e-2ce91fed986c"));

            migrationBuilder.DeleteData(
                table: "display_labels",
                keyColumn: "id",
                keyValue: new Guid("bbe89d23-41be-445a-c603-4950a7407487"));

            migrationBuilder.DeleteData(
                table: "display_labels",
                keyColumn: "id",
                keyValue: new Guid("bd0cc5a0-8414-f052-fce8-0e2d9db0d6e9"));

            migrationBuilder.DeleteData(
                table: "display_labels",
                keyColumn: "id",
                keyValue: new Guid("e6496cb1-5bea-22b4-a32b-cf0ca410172a"));

            migrationBuilder.DeleteData(
                table: "display_labels",
                keyColumn: "id",
                keyValue: new Guid("fb776e89-9f64-f3db-2d38-0fa4ac8c50d1"));

            migrationBuilder.DeleteData(
                table: "display_labels",
                keyColumn: "id",
                keyValue: new Guid("fbab4dc2-e190-0b78-3398-f8f924bdcc5c"));
        }
    }
}
