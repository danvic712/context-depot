using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextDepot.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class WorkspaceRecovery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("INSERT INTO public.application_settings (id,key,value,updated_at) VALUES ('019f59b0-e280-7820-8b13-5902f286e637','AgentSessions:EnableWorkspaceRecovery', 'false'::jsonb,CURRENT_TIMESTAMP),('019f59b0-e280-7820-8b13-5902f286e638','AgentSessions:WorkspaceRecoveryHours','24'::jsonb,CURRENT_TIMESTAMP) ON CONFLICT (normalized_key) DO NOTHING;");
            migrationBuilder.DropCheckConstraint(
                name: "ck_capture_route_state",
                schema: "public",
                table: "session_capture_turn_routes");

            migrationBuilder.AddColumn<string[]>(
                name: "project_aliases",
                schema: "public",
                table: "workspaces",
                type: "text[]",
                nullable: false,
                defaultValueSql: "ARRAY[]::text[]");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "confirmation_until",
                schema: "public",
                table: "session_capture_turn_routes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "initial_routing",
                schema: "public",
                table: "session_capture_turn_routes",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "project_revision",
                schema: "public",
                table: "session_capture_turn_routes",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "recovery_action",
                schema: "public",
                table: "session_capture_turn_routes",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "recovery_request",
                schema: "public",
                table: "session_capture_turn_routes",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_session_capture_turn_routes_state_confirmation_until",
                schema: "public",
                table: "session_capture_turn_routes",
                columns: new[] { "state", "confirmation_until" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_capture_route_state",
                schema: "public",
                table: "session_capture_turn_routes",
                sql: "state IN ('waiting_user','awaiting_workspace','pending','resolving','resolved','promoted','skipped','failed')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM public.application_settings WHERE id='019f59b0-e280-7820-8b13-5902f286e637' AND key='AgentSessions:EnableWorkspaceRecovery' OR id='019f59b0-e280-7820-8b13-5902f286e638' AND key='AgentSessions:WorkspaceRecoveryHours';");
            migrationBuilder.DropIndex(
                name: "IX_session_capture_turn_routes_state_confirmation_until",
                schema: "public",
                table: "session_capture_turn_routes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_capture_route_state",
                schema: "public",
                table: "session_capture_turn_routes");

            migrationBuilder.DropColumn(
                name: "project_aliases",
                schema: "public",
                table: "workspaces");

            migrationBuilder.DropColumn(
                name: "confirmation_until",
                schema: "public",
                table: "session_capture_turn_routes");

            migrationBuilder.DropColumn(
                name: "initial_routing",
                schema: "public",
                table: "session_capture_turn_routes");

            migrationBuilder.DropColumn(
                name: "project_revision",
                schema: "public",
                table: "session_capture_turn_routes");

            migrationBuilder.DropColumn(
                name: "recovery_action",
                schema: "public",
                table: "session_capture_turn_routes");

            migrationBuilder.DropColumn(
                name: "recovery_request",
                schema: "public",
                table: "session_capture_turn_routes");

            migrationBuilder.AddCheckConstraint(
                name: "ck_capture_route_state",
                schema: "public",
                table: "session_capture_turn_routes",
                sql: "state IN ('waiting_user','pending','resolving','resolved','promoted','skipped','failed')");
        }
    }
}
