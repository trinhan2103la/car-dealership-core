using System;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CarDealership.CoreService.Migrations
{
    /// <inheritdoc />
    public partial class AddLeads : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "led_leads",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference_code = table.Column<string>(type: "text", nullable: false),
                    type = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    full_name = table.Column<string>(type: "text", nullable: false),
                    phone_normalized = table.Column<string>(type: "text", nullable: false),
                    email = table.Column<string>(type: "text", nullable: true),
                    message = table.Column<string>(type: "text", nullable: true),
                    car_model_id = table.Column<Guid>(type: "uuid", nullable: true),
                    showroom_id = table.Column<Guid>(type: "uuid", nullable: true),
                    consent_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    consent_version = table.Column<string>(type: "text", nullable: false),
                    duplicate_of_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_possible_duplicate = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    preferred_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    confirmed_slot_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    registered_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    confirmed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    completed_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    cancelled_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    cancel_source = table.Column<string>(type: "text", nullable: true),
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
                    table.PrimaryKey("PK_led_leads", x => x.id);
                    table.CheckConstraint("ck_led_leads_cancel_source", "cancel_source IS NULL OR cancel_source IN ('Customer', 'Showroom')");
                    table.CheckConstraint("ck_led_leads_email", "email IS NULL OR length(email) <= 254");
                    table.CheckConstraint("ck_led_leads_full_name", "length(full_name) BETWEEN 2 AND 100");
                    table.CheckConstraint("ck_led_leads_message", "message IS NULL OR length(message) <= 1000");
                    table.CheckConstraint("ck_led_leads_phone", "phone_normalized ~ '^\\+84[0-9]{9}$'");
                    table.CheckConstraint("ck_led_leads_status", "status IN ('New', 'Contacted', 'Closed', 'Spam', 'Registered', 'Confirmed', 'Completed', 'Cancelled')");
                    table.CheckConstraint("ck_led_leads_test_drive_status", "(type = 'TestDrive') = (status IN ('Registered', 'Confirmed', 'Completed', 'Cancelled')) OR status = 'Spam' OR status = 'Closed'");
                    table.CheckConstraint("ck_led_leads_type", "type IN ('Consultation', 'TestDrive', 'ShowroomContact')");
                    table.ForeignKey(
                        name: "FK_led_leads_led_leads_duplicate_of_id",
                        column: x => x.duplicate_of_id,
                        principalTable: "led_leads",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "led_lead_history",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    lead_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    from_status = table.Column<string>(type: "text", nullable: true),
                    to_status = table.Column<string>(type: "text", nullable: true),
                    note = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_led_lead_history", x => x.id);
                    table.CheckConstraint("ck_led_lead_history_note", "note IS NULL OR length(note) <= 2000");
                    table.ForeignKey(
                        name: "FK_led_lead_history_led_leads_lead_id",
                        column: x => x.lead_id,
                        principalTable: "led_leads",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_led_lead_history_lead",
                table: "led_lead_history",
                columns: new[] { "lead_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_led_leads_duplicate",
                table: "led_leads",
                columns: new[] { "phone_normalized", "type", "car_model_id", "creation_time" },
                descending: new[] { false, false, false, true },
                filter: "status <> 'Spam'");

            migrationBuilder.CreateIndex(
                name: "IX_led_leads_duplicate_of_id",
                table: "led_leads",
                column: "duplicate_of_id");

            migrationBuilder.CreateIndex(
                name: "ix_led_leads_showroom",
                table: "led_leads",
                columns: new[] { "showroom_id", "creation_time" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_led_leads_type_status",
                table: "led_leads",
                columns: new[] { "type", "status" });

            migrationBuilder.CreateIndex(
                name: "ux_led_leads_reference_code",
                table: "led_leads",
                column: "reference_code",
                unique: true);
        
            // Lịch sử Lead append-only thật ở tầng DB (Req 12.6): role ứng dụng chỉ INSERT + SELECT.
            AppendOnlyForAppRole(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "led_lead_history");

            migrationBuilder.DropTable(
                name: "led_leads");
        }

        public const string AppRoleEnvironmentVariable = "DB_APP_ROLE";
        private static readonly Regex SafeRoleName = new("^[a-z_][a-z0-9_]{0,62}$", RegexOptions.Compiled);

        /// <summary>Giống AddAuditEntries: chưa đặt DB_APP_ROLE thì bỏ qua; đã đặt thì role phải tồn tại và khác role migrator.</summary>
        private static void AppendOnlyForAppRole(MigrationBuilder migrationBuilder)
        {
            var role = Environment.GetEnvironmentVariable(AppRoleEnvironmentVariable)?.Trim();
            if (string.IsNullOrEmpty(role))
            {
                return;
            }

            if (!SafeRoleName.IsMatch(role))
            {
                throw new InvalidOperationException(
                    $"{AppRoleEnvironmentVariable} không hợp lệ: chỉ chấp nhận ^[a-z_][a-z0-9_]{{0,62}}$.");
            }

            migrationBuilder.Sql($$"""
                DO $$
                DECLARE
                    app_role text := '{{role}}';
                BEGIN
                    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = app_role) THEN
                        RAISE EXCEPTION 'Role ung dung % khong ton tai. Tao role truoc khi chay migration.', app_role;
                    END IF;
                    IF app_role = current_user THEN
                        RAISE EXCEPTION 'Role ung dung % trung role dang chay migration. Tach 2 role.', app_role;
                    END IF;
                    EXECUTE format('REVOKE ALL ON TABLE led_lead_history FROM %I', app_role);
                    EXECUTE format('GRANT SELECT, INSERT ON TABLE led_lead_history TO %I', app_role);
                END
                $$;
                """);
        }    }
}
