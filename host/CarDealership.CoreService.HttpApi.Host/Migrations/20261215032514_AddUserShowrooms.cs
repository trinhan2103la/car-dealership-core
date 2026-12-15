using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CarDealership.CoreService.Migrations
{
    /// <inheritdoc />
    public partial class AddUserShowrooms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "shr_user_showrooms",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    showroom_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_shr_user_showrooms", x => new { x.user_id, x.showroom_id });
                    table.ForeignKey(
                        name: "FK_shr_user_showrooms_shr_showrooms_showroom_id",
                        column: x => x.showroom_id,
                        principalTable: "shr_showrooms",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_shr_user_showrooms_showroom",
                table: "shr_user_showrooms",
                column: "showroom_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "shr_user_showrooms");
        }
    }
}
