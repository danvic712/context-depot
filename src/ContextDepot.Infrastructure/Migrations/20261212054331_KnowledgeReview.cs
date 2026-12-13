using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextDepot.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class KnowledgeReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "review_basis",
                schema: "public",
                table: "session_capture_events",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "review_checked_at",
                schema: "public",
                table: "session_capture_events",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "review_retry_at",
                schema: "public",
                table: "session_capture_events",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "knowledge_review_issues",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source = table.Column<string>(type: "text", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    priority = table.Column<string>(type: "text", nullable: false),
                    fingerprint = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    remind_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    source_access_key_id = table.Column<Guid>(type: "uuid", nullable: true),
                    user_event_id = table.Column<Guid>(type: "uuid", nullable: true),
                    candidate_indices = table.Column<int[]>(type: "integer[]", nullable: true),
                    evidence_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    conflict_origin = table.Column<string>(type: "text", nullable: true),
                    comparison_status = table.Column<string>(type: "text", nullable: false),
                    obsolete_reason = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_knowledge_review_issues", x => x.id);
                    table.UniqueConstraint("AK_knowledge_review_issues_id_workspace_id", x => new { x.id, x.workspace_id });
                    table.ForeignKey(
                        name: "FK_knowledge_review_issues_workspaces_workspace_id",
                        column: x => x.workspace_id,
                        principalSchema: "public",
                        principalTable: "workspaces",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "knowledge_review_actions",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    issue_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    command_hash = table.Column<string>(type: "text", nullable: false),
                    actor = table.Column<string>(type: "text", nullable: false),
                    action = table.Column<string>(type: "text", nullable: false),
                    acted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: true),
                    result_context_id = table.Column<Guid>(type: "uuid", nullable: true),
                    result_status = table.Column<string>(type: "text", nullable: false),
                    result_version = table.Column<int>(type: "integer", nullable: false),
                    remind_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_knowledge_review_actions", x => x.id);
                    table.ForeignKey(
                        name: "FK_knowledge_review_actions_knowledge_review_issues_issue_id",
                        column: x => x.issue_id,
                        principalSchema: "public",
                        principalTable: "knowledge_review_issues",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "knowledge_review_targets",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    issue_id = table.Column<Guid>(type: "uuid", nullable: false),
                    context_id = table.Column<Guid>(type: "uuid", nullable: false),
                    snapshot_hash = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_knowledge_review_targets", x => x.id);
                    table.ForeignKey(
                        name: "FK_knowledge_review_targets_context_items_context_id_workspace~",
                        columns: x => new { x.context_id, x.workspace_id },
                        principalSchema: "public",
                        principalTable: "context_items",
                        principalColumns: new[] { "id", "workspace_id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_knowledge_review_targets_knowledge_review_issues_issue_id_w~",
                        columns: x => new { x.issue_id, x.workspace_id },
                        principalSchema: "public",
                        principalTable: "knowledge_review_issues",
                        principalColumns: new[] { "id", "workspace_id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_session_capture_events_processed_at_id",
                schema: "public",
                table: "session_capture_events",
                columns: new[] { "processed_at", "id" },
                filter: "review_basis IS NOT NULL AND review_checked_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_review_actions_issue_id_acted_at",
                schema: "public",
                table: "knowledge_review_actions",
                columns: new[] { "issue_id", "acted_at" });

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_review_actions_issue_id_request_id",
                schema: "public",
                table: "knowledge_review_actions",
                columns: new[] { "issue_id", "request_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_review_issues_workspace_id_fingerprint",
                schema: "public",
                table: "knowledge_review_issues",
                columns: new[] { "workspace_id", "fingerprint" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_review_issues_workspace_id_status_remind_at_id",
                schema: "public",
                table: "knowledge_review_issues",
                columns: new[] { "workspace_id", "status", "remind_at", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_review_targets_context_id_workspace_id",
                schema: "public",
                table: "knowledge_review_targets",
                columns: new[] { "context_id", "workspace_id" });

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_review_targets_issue_id_context_id",
                schema: "public",
                table: "knowledge_review_targets",
                columns: new[] { "issue_id", "context_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_review_targets_issue_id_workspace_id",
                schema: "public",
                table: "knowledge_review_targets",
                columns: new[] { "issue_id", "workspace_id" });

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_review_targets_workspace_id_context_id",
                schema: "public",
                table: "knowledge_review_targets",
                columns: new[] { "workspace_id", "context_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "knowledge_review_actions",
                schema: "public");

            migrationBuilder.DropTable(
                name: "knowledge_review_targets",
                schema: "public");

            migrationBuilder.DropTable(
                name: "knowledge_review_issues",
                schema: "public");

            migrationBuilder.DropIndex(
                name: "IX_session_capture_events_processed_at_id",
                schema: "public",
                table: "session_capture_events");

            migrationBuilder.DropColumn(
                name: "review_basis",
                schema: "public",
                table: "session_capture_events");

            migrationBuilder.DropColumn(
                name: "review_checked_at",
                schema: "public",
                table: "session_capture_events");

            migrationBuilder.DropColumn(
                name: "review_retry_at",
                schema: "public",
                table: "session_capture_events");
        }
    }
}
