using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CarDealership.CoreService.Migrations
{
    /// <inheritdoc />
    public partial class AddShowrooms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "shr_showrooms",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    address = table.Column<string>(type: "text", nullable: false),
                    province = table.Column<string>(type: "text", nullable: false),
                    phone_normalized = table.Column<string>(type: "text", nullable: false),
                    email = table.Column<string>(type: "text", nullable: true),
                    opening_hours = table.Column<string>(type: "jsonb", nullable: false),
                    latitude = table.Column<decimal>(type: "numeric(9,6)", nullable: true),
                    longitude = table.Column<decimal>(type: "numeric(9,6)", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    is_demo = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    extra_properties = table.Column<string>(type: "text", nullable: false),
                    concurrency_stamp = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    creation_time = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    creator_id = table.Column<Guid>(type: "uuid", nullable: true),
                    last_modification_time = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    last_modifier_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_shr_showrooms", x => x.id);
                    table.CheckConstraint("ck_shr_showrooms_address", "length(address) BETWEEN 1 AND 300");
                    table.CheckConstraint("ck_shr_showrooms_coordinates", "(latitude IS NULL) = (longitude IS NULL) AND (latitude IS NULL OR (latitude BETWEEN -90 AND 90 AND longitude BETWEEN -180 AND 180))");
                    table.CheckConstraint("ck_shr_showrooms_email", "email IS NULL OR length(email) <= 254");
                    table.CheckConstraint("ck_shr_showrooms_name", "length(name) BETWEEN 1 AND 150");
                    table.CheckConstraint("ck_shr_showrooms_opening_hours", "jsonb_typeof(opening_hours) = 'array' AND jsonb_array_length(opening_hours) = 7");
                    table.CheckConstraint("ck_shr_showrooms_phone", "phone_normalized ~ '^\\+84[0-9]{9}$'");
                    table.CheckConstraint("ck_shr_showrooms_province", "length(province) BETWEEN 1 AND 100");
                    table.CheckConstraint("ck_shr_showrooms_status", "status IN ('Active', 'Inactive')");
                });

            // UNIQUE (lower(name)): index biểu thức, EF không mô tả được nên tạo bằng SQL thô.
            // Là nơi quyết định cuối khi hai request trùng tên (kể cả khác hoa thường) đến đồng thời (Req 11.1).
            migrationBuilder.Sql("CREATE UNIQUE INDEX ux_shr_showrooms_lower_name ON shr_showrooms (lower(name));");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "shr_showrooms");
        }
    }
}
