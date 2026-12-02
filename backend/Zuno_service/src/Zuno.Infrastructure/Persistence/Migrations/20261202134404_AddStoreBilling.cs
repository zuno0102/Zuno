using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zuno.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStoreBilling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "app_store_product_id",
                table: "vacancy_fee_plans",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "display_app_price",
                table: "vacancy_fee_plans",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "play_product_id",
                table: "vacancy_fee_plans",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "last_payment_id",
                table: "vacancies",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(100)",
                oldMaxLength: 100,
                oldNullable: true);

            migrationBuilder.AddColumn<short>(
                name: "last_payment_channel",
                table: "vacancies",
                type: "smallint",
                nullable: false,
                defaultValue: (short)0);

            migrationBuilder.AddColumn<string>(
                name: "app_store_product_id",
                table: "subscription_plans",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "display_app_price",
                table: "subscription_plans",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "play_product_id",
                table: "subscription_plans",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "payment_id",
                table: "business_subscriptions",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(100)",
                oldMaxLength: 100,
                oldNullable: true);

            migrationBuilder.AddColumn<short>(
                name: "payment_channel",
                table: "business_subscriptions",
                type: "smallint",
                nullable: false,
                defaultValue: (short)0);

            migrationBuilder.CreateTable(
                name: "store_purchases",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    channel = table.Column<short>(type: "smallint", nullable: false),
                    store_transaction_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    product_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<short>(type: "smallint", nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchased_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    days = table.Column<int>(type: "integer", nullable: false),
                    purchase_token = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    refunded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_date = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    modified_date = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<Guid>(type: "uuid", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<short>(type: "smallint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_store_purchases", x => x.id);
                });

            migrationBuilder.UpdateData(
                table: "subscription_plans",
                keyColumn: "id",
                keyValue: new Guid("c6666666-0000-0000-0000-000000000001"),
                columns: new[] { "app_store_product_id", "display_app_price", "play_product_id" },
                values: new object[] { null, null, null });

            migrationBuilder.UpdateData(
                table: "subscription_plans",
                keyColumn: "id",
                keyValue: new Guid("c6666666-0000-0000-0000-000000000002"),
                columns: new[] { "app_store_product_id", "display_app_price", "play_product_id" },
                values: new object[] { "zuno.plan.service_monthly", null, "zuno.plan.service_monthly" });

            migrationBuilder.UpdateData(
                table: "subscription_plans",
                keyColumn: "id",
                keyValue: new Guid("c6666666-0000-0000-0000-000000000003"),
                columns: new[] { "app_store_product_id", "display_app_price", "play_product_id" },
                values: new object[] { "zuno.plan.service_annual", null, "zuno.plan.service_annual" });

            migrationBuilder.UpdateData(
                table: "subscription_plans",
                keyColumn: "id",
                keyValue: new Guid("c6666666-0000-0000-0000-000000000004"),
                columns: new[] { "app_store_product_id", "display_app_price", "play_product_id" },
                values: new object[] { "zuno.plan.rent_monthly", null, "zuno.plan.rent_monthly" });

            migrationBuilder.UpdateData(
                table: "subscription_plans",
                keyColumn: "id",
                keyValue: new Guid("c6666666-0000-0000-0000-000000000005"),
                columns: new[] { "app_store_product_id", "display_app_price", "play_product_id" },
                values: new object[] { "zuno.plan.rent_annual", null, "zuno.plan.rent_annual" });

            migrationBuilder.UpdateData(
                table: "subscription_plans",
                keyColumn: "id",
                keyValue: new Guid("c6666666-0000-0000-0000-000000000006"),
                columns: new[] { "app_store_product_id", "display_app_price", "play_product_id" },
                values: new object[] { "zuno.plan.marketplace_monthly", null, "zuno.plan.marketplace_monthly" });

            migrationBuilder.UpdateData(
                table: "subscription_plans",
                keyColumn: "id",
                keyValue: new Guid("c6666666-0000-0000-0000-000000000007"),
                columns: new[] { "app_store_product_id", "display_app_price", "play_product_id" },
                values: new object[] { "zuno.plan.marketplace_annual", null, "zuno.plan.marketplace_annual" });

            migrationBuilder.UpdateData(
                table: "subscription_plans",
                keyColumn: "id",
                keyValue: new Guid("c6666666-0000-0000-0000-000000000008"),
                columns: new[] { "app_store_product_id", "display_app_price", "play_product_id" },
                values: new object[] { "zuno.plan.service_rent_monthly", null, "zuno.plan.service_rent_monthly" });

            migrationBuilder.UpdateData(
                table: "subscription_plans",
                keyColumn: "id",
                keyValue: new Guid("c6666666-0000-0000-0000-000000000009"),
                columns: new[] { "app_store_product_id", "display_app_price", "play_product_id" },
                values: new object[] { "zuno.plan.service_rent_annual", null, "zuno.plan.service_rent_annual" });

            migrationBuilder.UpdateData(
                table: "subscription_plans",
                keyColumn: "id",
                keyValue: new Guid("c6666666-0000-0000-0000-000000000010"),
                columns: new[] { "app_store_product_id", "display_app_price", "play_product_id" },
                values: new object[] { "zuno.plan.service_marketplace_monthly", null, "zuno.plan.service_marketplace_monthly" });

            migrationBuilder.UpdateData(
                table: "subscription_plans",
                keyColumn: "id",
                keyValue: new Guid("c6666666-0000-0000-0000-000000000011"),
                columns: new[] { "app_store_product_id", "display_app_price", "play_product_id" },
                values: new object[] { "zuno.plan.service_marketplace_annual", null, "zuno.plan.service_marketplace_annual" });

            migrationBuilder.UpdateData(
                table: "subscription_plans",
                keyColumn: "id",
                keyValue: new Guid("c6666666-0000-0000-0000-000000000012"),
                columns: new[] { "app_store_product_id", "display_app_price", "play_product_id" },
                values: new object[] { "zuno.plan.rent_marketplace_monthly", null, "zuno.plan.rent_marketplace_monthly" });

            migrationBuilder.UpdateData(
                table: "subscription_plans",
                keyColumn: "id",
                keyValue: new Guid("c6666666-0000-0000-0000-000000000013"),
                columns: new[] { "app_store_product_id", "display_app_price", "play_product_id" },
                values: new object[] { "zuno.plan.rent_marketplace_annual", null, "zuno.plan.rent_marketplace_annual" });

            migrationBuilder.UpdateData(
                table: "subscription_plans",
                keyColumn: "id",
                keyValue: new Guid("c6666666-0000-0000-0000-000000000014"),
                columns: new[] { "app_store_product_id", "display_app_price", "play_product_id" },
                values: new object[] { "zuno.plan.all3_monthly", null, "zuno.plan.all3_monthly" });

            migrationBuilder.UpdateData(
                table: "subscription_plans",
                keyColumn: "id",
                keyValue: new Guid("c6666666-0000-0000-0000-000000000015"),
                columns: new[] { "app_store_product_id", "display_app_price", "play_product_id" },
                values: new object[] { "zuno.plan.all3_annual", null, "zuno.plan.all3_annual" });

            migrationBuilder.UpdateData(
                table: "vacancy_fee_plans",
                keyColumn: "id",
                keyValue: new Guid("c5555555-0000-0000-0000-000000000001"),
                columns: new[] { "app_store_product_id", "display_app_price", "play_product_id" },
                values: new object[] { "zuno.hiring.30d", null, "zuno.hiring.30d" });

            migrationBuilder.UpdateData(
                table: "vacancy_fee_plans",
                keyColumn: "id",
                keyValue: new Guid("c5555555-0000-0000-0000-000000000002"),
                columns: new[] { "app_store_product_id", "display_app_price", "play_product_id" },
                values: new object[] { "zuno.hiring.60d", null, "zuno.hiring.60d" });

            migrationBuilder.UpdateData(
                table: "vacancy_fee_plans",
                keyColumn: "id",
                keyValue: new Guid("c5555555-0000-0000-0000-000000000003"),
                columns: new[] { "app_store_product_id", "display_app_price", "play_product_id" },
                values: new object[] { "zuno.hiring.180d", null, "zuno.hiring.180d" });

            migrationBuilder.CreateIndex(
                name: "ix_store_purchases_owner",
                table: "store_purchases",
                column: "owner_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_store_purchases_purchase_token",
                table: "store_purchases",
                column: "purchase_token",
                filter: "purchase_token IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_store_purchases_channel_transaction",
                table: "store_purchases",
                columns: new[] { "channel", "store_transaction_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "store_purchases");

            migrationBuilder.DropColumn(
                name: "app_store_product_id",
                table: "vacancy_fee_plans");

            migrationBuilder.DropColumn(
                name: "display_app_price",
                table: "vacancy_fee_plans");

            migrationBuilder.DropColumn(
                name: "play_product_id",
                table: "vacancy_fee_plans");

            migrationBuilder.DropColumn(
                name: "last_payment_channel",
                table: "vacancies");

            migrationBuilder.DropColumn(
                name: "app_store_product_id",
                table: "subscription_plans");

            migrationBuilder.DropColumn(
                name: "display_app_price",
                table: "subscription_plans");

            migrationBuilder.DropColumn(
                name: "play_product_id",
                table: "subscription_plans");

            migrationBuilder.DropColumn(
                name: "payment_channel",
                table: "business_subscriptions");

            migrationBuilder.AlterColumn<string>(
                name: "last_payment_id",
                table: "vacancies",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "payment_id",
                table: "business_subscriptions",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200,
                oldNullable: true);
        }
    }
}
