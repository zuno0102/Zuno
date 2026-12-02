using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Zuno.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAdminConsole : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "banner_image_rules",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    width = table.Column<int>(type: "integer", nullable: false),
                    height = table.Column<int>(type: "integer", nullable: false),
                    max_kb = table.Column<int>(type: "integer", nullable: false),
                    allowed_types = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    allow_crop = table.Column<bool>(type: "boolean", nullable: false),
                    review_before_showing = table.Column<bool>(type: "boolean", nullable: false),
                    max_live_per_area = table.Column<int>(type: "integer", nullable: false),
                    created_date = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    modified_date = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<Guid>(type: "uuid", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<short>(type: "smallint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_banner_image_rules", x => x.id);
                    table.CheckConstraint("ck_banner_image_rules_kb", "max_kb BETWEEN 20 AND 5000");
                    table.CheckConstraint("ck_banner_image_rules_live", "max_live_per_area BETWEEN 1 AND 20");
                    table.CheckConstraint("ck_banner_image_rules_size", "width BETWEEN 100 AND 4000 AND height BETWEEN 100 AND 4000");
                });

            migrationBuilder.CreateTable(
                name: "banner_plans",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    area = table.Column<short>(type: "smallint", nullable: false),
                    days = table.Column<int>(type: "integer", nullable: false),
                    price = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    display_order = table.Column<short>(type: "smallint", nullable: false),
                    play_product_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    app_store_product_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    created_date = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    modified_date = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<Guid>(type: "uuid", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<short>(type: "smallint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_banner_plans", x => x.id);
                    table.CheckConstraint("ck_banner_plans_area", "area BETWEEN 1 AND 3");
                    table.CheckConstraint("ck_banner_plans_days", "days BETWEEN 1 AND 365");
                    table.CheckConstraint("ck_banner_plans_price", "price >= 0");
                });

            migrationBuilder.CreateTable(
                name: "renewal_items",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    renews_on = table.Column<DateOnly>(type: "date", nullable: false),
                    repeat = table.Column<short>(type: "smallint", nullable: false),
                    cost = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    url = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    is_archived = table.Column<bool>(type: "boolean", nullable: false),
                    last_reminder_key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    created_date = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    modified_date = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<Guid>(type: "uuid", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<short>(type: "smallint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_renewal_items", x => x.id);
                    table.CheckConstraint("ck_renewal_items_repeat", "repeat BETWEEN 1 AND 3");
                });

            migrationBuilder.InsertData(
                table: "banner_image_rules",
                columns: new[] { "id", "allow_crop", "allowed_types", "created_by", "created_date", "height", "is_deleted", "max_kb", "max_live_per_area", "modified_by", "modified_date", "review_before_showing", "status", "width" },
                values: new object[] { new Guid("c7777777-0000-0000-0000-000000000001"), true, "jpg,png,webp", null, new DateTimeOffset(new DateTime(2026, 12, 2, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 400, false, 300, 5, null, null, true, (short)1, 1200 });

            migrationBuilder.InsertData(
                table: "banner_plans",
                columns: new[] { "id", "app_store_product_id", "area", "created_by", "created_date", "days", "display_order", "is_active", "is_deleted", "modified_by", "modified_date", "play_product_id", "price", "status" },
                values: new object[,]
                {
                    { new Guid("c7777777-0000-0000-0001-000000000011"), null, (short)1, null, new DateTimeOffset(new DateTime(2026, 12, 2, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 7, (short)11, true, false, null, null, null, 199m, (short)1 },
                    { new Guid("c7777777-0000-0000-0001-000000000012"), null, (short)1, null, new DateTimeOffset(new DateTime(2026, 12, 2, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 30, (short)12, true, false, null, null, null, 599m, (short)1 },
                    { new Guid("c7777777-0000-0000-0001-000000000021"), null, (short)2, null, new DateTimeOffset(new DateTime(2026, 12, 2, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 15, (short)21, true, false, null, null, null, 299m, (short)1 },
                    { new Guid("c7777777-0000-0000-0001-000000000031"), null, (short)3, null, new DateTimeOffset(new DateTime(2026, 12, 2, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 15, (short)31, true, false, null, null, null, 349m, (short)1 }
                });

            migrationBuilder.InsertData(
                table: "display_labels",
                columns: new[] { "id", "code", "created_by", "created_date", "detail", "group", "icon_name", "is_deleted", "label", "modified_by", "modified_date", "short_label", "sort_order", "status", "tone" },
                values: new object[] { new Guid("cc98970e-94e1-dedb-fc8e-aa265c3c6914"), "RenewalDue", null, new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "NotificationKind", "event_repeat_outlined", false, "Renewal due", null, null, null, 41, (short)1, null });

            migrationBuilder.CreateIndex(
                name: "ix_renewal_items_archived_renews_on",
                table: "renewal_items",
                columns: new[] { "is_archived", "renews_on" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "banner_image_rules");

            migrationBuilder.DropTable(
                name: "banner_plans");

            migrationBuilder.DropTable(
                name: "renewal_items");

            migrationBuilder.DeleteData(
                table: "display_labels",
                keyColumn: "id",
                keyValue: new Guid("cc98970e-94e1-dedb-fc8e-aa265c3c6914"));
        }
    }
}
