using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextDepot.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CaptureDiagnostics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "diagnostic_basis",
                schema: "public",
                table: "session_capture_events",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "extracted_at",
                schema: "public",
                table: "session_capture_events",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "verified_at",
                schema: "public",
                table: "session_capture_events",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "diagnostic_basis",
                schema: "public",
                table: "session_capture_events");

            migrationBuilder.DropColumn(
                name: "extracted_at",
                schema: "public",
                table: "session_capture_events");

            migrationBuilder.DropColumn(
                name: "verified_at",
                schema: "public",
                table: "session_capture_events");
        }
    }
}
