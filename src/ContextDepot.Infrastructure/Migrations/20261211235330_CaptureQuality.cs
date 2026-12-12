using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextDepot.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CaptureQuality : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "knowledge_revision",
                schema: "public",
                table: "workspaces",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<string>(
                name: "encrypted_progress",
                schema: "public",
                table: "session_capture_turn_routes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "extraction_attempt_count",
                schema: "public",
                table: "session_capture_turn_routes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "extraction_reason",
                schema: "public",
                table: "session_capture_turn_routes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "persistence_attempt_count",
                schema: "public",
                table: "session_capture_turn_routes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "processing_stage",
                schema: "public",
                table: "session_capture_turn_routes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "verification_attempt_count",
                schema: "public",
                table: "session_capture_turn_routes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "encrypted_progress",
                schema: "public",
                table: "session_capture_events",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "extraction_reason",
                schema: "public",
                table: "session_capture_events",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "processing_stage",
                schema: "public",
                table: "session_capture_events",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "verification_attempt_count",
                schema: "public",
                table: "session_capture_events",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string[]>(
                name: "capture_properties",
                schema: "public",
                table: "context_items",
                type: "text[]",
                nullable: true);

            migrationBuilder.AddColumn<string[]>(
                name: "capture_text",
                schema: "public",
                table: "context_items",
                type: "text[]",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_capture_properties",
                schema: "public",
                table: "context_items",
                column: "capture_properties",
                filter: "status = 'Active'")
                .Annotation("Npgsql:IndexMethod", "gin");

            migrationBuilder.CreateIndex(
                name: "ix_capture_text",
                schema: "public",
                table: "context_items",
                column: "capture_text",
                filter: "status = 'Active'")
                .Annotation("Npgsql:IndexMethod", "gin");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "knowledge_revision",
                schema: "public",
                table: "workspaces");

            migrationBuilder.DropIndex(
                name: "ix_capture_properties",
                schema: "public",
                table: "context_items");

            migrationBuilder.DropIndex(
                name: "ix_capture_text",
                schema: "public",
                table: "context_items");

            migrationBuilder.DropColumn(
                name: "capture_properties",
                schema: "public",
                table: "context_items");

            migrationBuilder.DropColumn(
                name: "capture_text",
                schema: "public",
                table: "context_items");

            migrationBuilder.DropColumn(
                name: "encrypted_progress",
                schema: "public",
                table: "session_capture_turn_routes");

            migrationBuilder.DropColumn(
                name: "extraction_attempt_count",
                schema: "public",
                table: "session_capture_turn_routes");

            migrationBuilder.DropColumn(
                name: "extraction_reason",
                schema: "public",
                table: "session_capture_turn_routes");

            migrationBuilder.DropColumn(
                name: "persistence_attempt_count",
                schema: "public",
                table: "session_capture_turn_routes");

            migrationBuilder.DropColumn(
                name: "processing_stage",
                schema: "public",
                table: "session_capture_turn_routes");

            migrationBuilder.DropColumn(
                name: "verification_attempt_count",
                schema: "public",
                table: "session_capture_turn_routes");

            migrationBuilder.DropColumn(
                name: "encrypted_progress",
                schema: "public",
                table: "session_capture_events");

            migrationBuilder.DropColumn(
                name: "extraction_reason",
                schema: "public",
                table: "session_capture_events");

            migrationBuilder.DropColumn(
                name: "processing_stage",
                schema: "public",
                table: "session_capture_events");

            migrationBuilder.DropColumn(
                name: "verification_attempt_count",
                schema: "public",
                table: "session_capture_events");
        }
    }
}
