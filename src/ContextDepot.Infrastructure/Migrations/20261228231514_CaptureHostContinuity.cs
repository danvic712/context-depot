using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextDepot.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CaptureHostContinuity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "host_parent_id",
                schema: "public",
                table: "session_capture_turn_routes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "host_project",
                schema: "public",
                table: "session_capture_turn_routes",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "host_revision",
                schema: "public",
                table: "session_capture_turn_routes",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_session_capture_turn_routes_access_key_id_host_project_crea~",
                schema: "public",
                table: "session_capture_turn_routes",
                columns: new[] { "access_key_id", "host_project", "created_at" },
                filter: "host_project IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_session_capture_turn_routes_access_key_id_host_project_crea~",
                schema: "public",
                table: "session_capture_turn_routes");

            migrationBuilder.DropColumn(
                name: "host_parent_id",
                schema: "public",
                table: "session_capture_turn_routes");

            migrationBuilder.DropColumn(
                name: "host_project",
                schema: "public",
                table: "session_capture_turn_routes");

            migrationBuilder.DropColumn(
                name: "host_revision",
                schema: "public",
                table: "session_capture_turn_routes");
        }
    }
}
