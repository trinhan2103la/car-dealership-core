using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CarDealership.CoreService.Migrations
{
    /// <inheritdoc />
    public partial class AnalyticsTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ana_aggregation_runs",
                columns: table => new
                {
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    computed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    error = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ana_aggregation_runs", x => x.day);
                    table.CheckConstraint("ck_ana_aggregation_runs_status", "status IN ('Succeeded', 'Failed')");
                });

            migrationBuilder.CreateTable(
                name: "ana_daily_car_views",
                columns: table => new
                {
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    car_model_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_demo = table.Column<bool>(type: "boolean", nullable: false),
                    views = table.Column<int>(type: "integer", nullable: false),
                    unique_viewers = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ana_daily_car_views", x => new { x.day, x.car_model_id, x.is_demo });
                });

            migrationBuilder.CreateTable(
                name: "ana_daily_leads",
                columns: table => new
                {
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    lead_type = table.Column<string>(type: "text", nullable: false),
                    showroom_id = table.Column<Guid>(type: "uuid", nullable: false),
                    car_model_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_demo = table.Column<bool>(type: "boolean", nullable: false),
                    count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ana_daily_leads", x => new { x.day, x.lead_type, x.showroom_id, x.car_model_id, x.is_demo });
                    table.CheckConstraint("ck_ana_daily_leads_type", "lead_type IN ('Consultation', 'TestDrive', 'ShowroomContact')");
                });

            migrationBuilder.CreateTable(
                name: "ana_daily_test_drives",
                columns: table => new
                {
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    showroom_id = table.Column<Guid>(type: "uuid", nullable: false),
                    car_model_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_demo = table.Column<bool>(type: "boolean", nullable: false),
                    count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ana_daily_test_drives", x => new { x.day, x.status, x.showroom_id, x.car_model_id, x.is_demo });
                    table.CheckConstraint("ck_ana_daily_test_drives_status", "status IN ('Registered', 'Confirmed', 'Completed', 'Cancelled')");
                });

            migrationBuilder.CreateTable(
                name: "ana_daily_traffic",
                columns: table => new
                {
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    is_demo = table.Column<bool>(type: "boolean", nullable: false),
                    visits = table.Column<int>(type: "integer", nullable: false),
                    unique_visitors = table.Column<int>(type: "integer", nullable: false),
                    page_views = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ana_daily_traffic", x => new { x.day, x.is_demo });
                });

            migrationBuilder.CreateTable(
                name: "ana_drop_counters",
                columns: table => new
                {
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    count = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ana_drop_counters", x => new { x.day, x.reason });
                });

            migrationBuilder.CreateTable(
                name: "ana_events",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    type = table.Column<string>(type: "text", nullable: false),
                    visitor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    path = table.Column<string>(type: "text", maxLength: 512, nullable: false),
                    car_model_id = table.Column<Guid>(type: "uuid", nullable: true),
                    referrer_domain = table.Column<string>(type: "text", maxLength: 253, nullable: false),
                    device = table.Column<string>(type: "text", nullable: false),
                    client_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    received_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    is_demo = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ana_events", x => x.id);
                    table.CheckConstraint("ck_ana_events_device", "device IN ('mobile', 'tablet', 'desktop')");
                    table.CheckConstraint("ck_ana_events_type", "type IN ('page_view', 'car_detail_view')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_ana_events_received_at",
                table: "ana_events",
                column: "received_at");

            migrationBuilder.CreateIndex(
                name: "ix_ana_events_visitor_client_at",
                table: "ana_events",
                columns: new[] { "visitor_id", "client_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ana_aggregation_runs");

            migrationBuilder.DropTable(
                name: "ana_daily_car_views");

            migrationBuilder.DropTable(
                name: "ana_daily_leads");

            migrationBuilder.DropTable(
                name: "ana_daily_test_drives");

            migrationBuilder.DropTable(
                name: "ana_daily_traffic");

            migrationBuilder.DropTable(
                name: "ana_drop_counters");

            migrationBuilder.DropTable(
                name: "ana_events");
        }
    }
}
