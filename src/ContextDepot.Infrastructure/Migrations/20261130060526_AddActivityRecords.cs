using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextDepot.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddActivityRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                schema: "public",
                table: "application_settings",
                columns: new[] { "id", "key", "updated_at", "value" },
                columnTypes: new[] { "uuid", "text", "timestamp with time zone", "jsonb" },
                values: new object[] { new Guid("01a230f4-0000-7000-8000-000000000001"), "ActivityRecords:CollectionEnabled",
                    new DateTimeOffset(2026, 11, 30, 6, 5, 26, TimeSpan.Zero), "false" });

            migrationBuilder.CreateTable(
                name: "agent_calls",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    access_key_id = table.Column<Guid>(type: "uuid", nullable: false),
                    agent_source = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    tool_name = table.Column<string>(type: "text", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    duration_ms = table.Column<long>(type: "bigint", nullable: false),
                    outcome = table.Column<string>(type: "text", nullable: false),
                    error_category = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_agent_calls", x => x.id);
                    table.CheckConstraint("ck_agent_calls_agent_source", "agent_source IS NULL OR (agent_source ~ '^[a-z0-9][a-z0-9._-]{0,63}$' AND agent_source <> 'unknown')");
                    table.CheckConstraint("ck_agent_calls_duration", "duration_ms >= 0");
                    table.CheckConstraint("ck_agent_calls_error_category", "error_category IS NULL OR (outcome = 'failed' AND\n    error_category IN ('invalidArgument', 'workspaceDenied', 'notFound', 'conflict', 'toolError'))");
                    table.CheckConstraint("ck_agent_calls_outcome", "outcome IN ('succeeded', 'failed', 'canceled')");
                });

            migrationBuilder.CreateTable(
                name: "daily_statistics",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    utc_day = table.Column<DateOnly>(type: "date", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    content_kind = table.Column<string>(type: "text", nullable: false),
                    knowledge_id = table.Column<Guid>(type: "uuid", nullable: false),
                    aggregate_level = table.Column<string>(type: "text", nullable: false),
                    version_bucket = table.Column<string>(type: "text", nullable: false),
                    tool_name = table.Column<string>(type: "text", nullable: false),
                    presentation = table.Column<string>(type: "text", nullable: false),
                    served_count = table.Column<long>(type: "bigint", nullable: false),
                    last_served_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_daily_statistics", x => x.id);
                    table.CheckConstraint("ck_daily_statistics_count", "served_count > 0");
                    table.CheckConstraint("ck_daily_statistics_dimension", "(aggregate_level = 'overall' AND version_bucket = 'all' AND (\n    (content_kind = 'context' AND presentation IN ('contextResult', 'contextDetail')) OR\n    (content_kind = 'document' AND presentation IN ('excerpt', 'fullDocument'))))\nOR (aggregate_level = 'version' AND content_kind = 'document' AND presentation IN ('excerpt', 'fullDocument')\n    AND (version_bucket = 'unknown' OR version_bucket ~ '^[a-f0-9]{64}$'))");
                });

            migrationBuilder.CreateTable(
                name: "knowledge_deliveries",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    call_id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    context_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    document_id = table.Column<Guid>(type: "uuid", nullable: true),
                    presentation = table.Column<string>(type: "text", nullable: false),
                    served_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version_buckets = table.Column<string[]>(type: "text[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_knowledge_deliveries", x => x.id);
                    table.CheckConstraint("ck_knowledge_deliveries_one_knowledge_id", "(context_item_id IS NULL) <> (document_id IS NULL)");
                    table.CheckConstraint("ck_knowledge_deliveries_presentation_versions", "(context_item_id IS NOT NULL AND presentation IN ('contextResult', 'contextDetail') AND cardinality(version_buckets) = 0)\nOR (document_id IS NOT NULL AND presentation IN ('excerpt', 'fullDocument') AND array_ndims(version_buckets) = 1\n    AND cardinality(version_buckets) > 0 AND array_position(version_buckets, NULL) IS NULL\n    AND NOT jsonb_path_exists(to_jsonb(version_buckets),\n        '$[*] ? (!(@ like_regex \"^(unknown|[0-9a-f]{64})$\"))'))");
                    table.ForeignKey(
                        name: "fk_knowledge_deliveries_agent_calls",
                        column: x => x.call_id,
                        principalSchema: "public",
                        principalTable: "agent_calls",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_agent_calls_started_at_id",
                schema: "public",
                table: "agent_calls",
                columns: new[] { "started_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_daily_statistics_knowledge_day",
                schema: "public",
                table: "daily_statistics",
                columns: new[] { "workspace_id", "content_kind", "knowledge_id", "utc_day" });

            migrationBuilder.CreateIndex(
                name: "ux_daily_statistics_dimensions",
                schema: "public",
                table: "daily_statistics",
                columns: new[] { "utc_day", "workspace_id", "content_kind", "knowledge_id", "aggregate_level", "version_bucket", "tool_name", "presentation" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_deliveries_call_served_at_id",
                schema: "public",
                table: "knowledge_deliveries",
                columns: new[] { "call_id", "served_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_deliveries_context_served_at_id",
                schema: "public",
                table: "knowledge_deliveries",
                columns: new[] { "workspace_id", "context_item_id", "served_at", "id" },
                filter: "context_item_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_deliveries_document_served_at_id",
                schema: "public",
                table: "knowledge_deliveries",
                columns: new[] { "workspace_id", "document_id", "served_at", "id" },
                filter: "document_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_deliveries_served_at",
                schema: "public",
                table: "knowledge_deliveries",
                column: "served_at");

            migrationBuilder.CreateIndex(
                name: "ux_knowledge_deliveries_call_context",
                schema: "public",
                table: "knowledge_deliveries",
                columns: new[] { "call_id", "workspace_id", "context_item_id" },
                unique: true,
                filter: "context_item_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_knowledge_deliveries_call_document",
                schema: "public",
                table: "knowledge_deliveries",
                columns: new[] { "call_id", "workspace_id", "document_id" },
                unique: true,
                filter: "document_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM public.application_settings
                WHERE key = 'ActivityRecords:CollectionEnabled'
                   OR starts_with(key, 'ActivityRecords:CollectionTransition:');
                """);

            migrationBuilder.DropTable(
                name: "daily_statistics",
                schema: "public");

            migrationBuilder.DropTable(
                name: "knowledge_deliveries",
                schema: "public");

            migrationBuilder.DropTable(
                name: "agent_calls",
                schema: "public");
        }
    }
}
