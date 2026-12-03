using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ContextDepot.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddOtlpActivityRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "otel");

            migrationBuilder.CreateTable(
                name: "knowledge_daily",
                schema: "otel",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    utc_day = table.Column<DateOnly>(type: "date", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    knowledge_kind = table.Column<string>(type: "text", nullable: false),
                    knowledge_id = table.Column<Guid>(type: "uuid", nullable: false),
                    aggregate_level = table.Column<string>(type: "text", nullable: false),
                    version_bucket = table.Column<string>(type: "text", nullable: false),
                    tool_name = table.Column<string>(type: "text", nullable: false),
                    presentation = table.Column<string>(type: "text", nullable: false),
                    served_count = table.Column<long>(type: "bigint", nullable: false),
                    last_served_at_unix_nano = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_knowledge_daily", x => x.id);
                    table.CheckConstraint("ck_knowledge_daily_count", "served_count > 0 AND last_served_at_unix_nano >= 0");
                    table.CheckConstraint("ck_knowledge_daily_dimension", "(aggregate_level = 'overall' AND version_bucket = 'all' AND (\n    (knowledge_kind = 'context' AND presentation IN ('contextResult', 'contextDetail')) OR\n    (knowledge_kind = 'document' AND presentation IN ('excerpt', 'fullDocument'))))\nOR (aggregate_level = 'version' AND knowledge_kind = 'document' AND presentation IN ('excerpt', 'fullDocument')\n    AND (version_bucket = 'unknown' OR version_bucket ~ '^[a-f0-9]{64}$'))");
                });

            migrationBuilder.CreateTable(
                name: "spans",
                schema: "otel",
                columns: table => new
                {
                    trace_id = table.Column<byte[]>(type: "bytea", nullable: false),
                    span_id = table.Column<byte[]>(type: "bytea", nullable: false),
                    parent_span_id = table.Column<byte[]>(type: "bytea", nullable: true),
                    resource = table.Column<string>(type: "jsonb", nullable: false),
                    instrumentation_scope = table.Column<string>(type: "jsonb", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    kind = table.Column<short>(type: "smallint", nullable: false),
                    start_time_unix_nano = table.Column<long>(type: "bigint", nullable: false),
                    end_time_unix_nano = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(type: "jsonb", nullable: true),
                    attributes = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    dropped_attributes_count = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    dropped_events_count = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_spans", x => new { x.trace_id, x.span_id });
                    table.CheckConstraint("ck_spans_counts", "dropped_attributes_count BETWEEN 0 AND 4294967295 AND dropped_events_count BETWEEN 0 AND 4294967295");
                    table.CheckConstraint("ck_spans_ids", "octet_length(trace_id) = 16 AND trace_id <> decode('00000000000000000000000000000000', 'hex') AND octet_length(span_id) = 8 AND span_id <> decode('0000000000000000', 'hex') AND (parent_span_id IS NULL OR (octet_length(parent_span_id) = 8 AND parent_span_id <> decode('0000000000000000', 'hex')))");
                    table.CheckConstraint("ck_spans_json_shapes", "jsonb_typeof(resource) = 'object' AND jsonb_typeof(instrumentation_scope) = 'object' AND (status IS NULL OR jsonb_typeof(status) = 'object') AND jsonb_typeof(attributes) = 'array'");
                    table.CheckConstraint("ck_spans_kind", "kind BETWEEN 0 AND 5");
                    table.CheckConstraint("ck_spans_time", "start_time_unix_nano >= 0 AND end_time_unix_nano >= start_time_unix_nano");
                });

            migrationBuilder.CreateTable(
                name: "span_events",
                schema: "otel",
                columns: table => new
                {
                    trace_id = table.Column<byte[]>(type: "bytea", nullable: false),
                    span_id = table.Column<byte[]>(type: "bytea", nullable: false),
                    event_index = table.Column<int>(type: "integer", nullable: false),
                    time_unix_nano = table.Column<long>(type: "bigint", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    attributes = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    dropped_attributes_count = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_span_events", x => new { x.trace_id, x.span_id, x.event_index });
                    table.CheckConstraint("ck_span_events_count", "dropped_attributes_count BETWEEN 0 AND 4294967295");
                    table.CheckConstraint("ck_span_events_index_time", "event_index >= 0 AND time_unix_nano >= 0");
                    table.CheckConstraint("ck_span_events_json_shape", "jsonb_typeof(attributes) = 'array'");
                    table.ForeignKey(
                        name: "fk_span_events_spans",
                        columns: x => new { x.trace_id, x.span_id },
                        principalSchema: "otel",
                        principalTable: "spans",
                        principalColumns: new[] { "trace_id", "span_id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_daily_knowledge_day",
                schema: "otel",
                table: "knowledge_daily",
                columns: new[] { "workspace_id", "knowledge_kind", "knowledge_id", "utc_day" });

            migrationBuilder.CreateIndex(
                name: "ux_knowledge_daily_dimensions",
                schema: "otel",
                table: "knowledge_daily",
                columns: new[] { "utc_day", "workspace_id", "knowledge_kind", "knowledge_id", "aggregate_level", "version_bucket", "tool_name", "presentation" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_span_events_span_page",
                schema: "otel",
                table: "span_events",
                columns: new[] { "trace_id", "span_id", "time_unix_nano", "event_index" },
                descending: new[] { false, false, true, true });

            migrationBuilder.CreateIndex(
                name: "ix_spans_activity_page",
                schema: "otel",
                table: "spans",
                columns: new[] { "start_time_unix_nano", "trace_id", "span_id" },
                descending: new bool[0],
                filter: "name = 'context-depot.mcp.call'");

            migrationBuilder.Sql("""
                CREATE VIEW otel.activity_calls AS
                SELECT trace_id, span_id, start_time_unix_nano, end_time_unix_nano,
                       (jsonb_path_query_first(attributes, '$[*] ? (@.key == "context-depot.access_key.id").value.stringValue') #>> '{}')::uuid AS access_key_id,
                       (jsonb_path_query_first(attributes, '$[*] ? (@.key == "context-depot.tool.name").value.stringValue') #>> '{}') AS tool_name,
                       (jsonb_path_query_first(attributes, '$[*] ? (@.key == "context-depot.agent.source").value.stringValue') #>> '{}') AS agent_source,
                       (jsonb_path_query_first(attributes, '$[*] ? (@.key == "context-depot.call.outcome").value.stringValue') #>> '{}') AS outcome,
                       (jsonb_path_query_first(attributes, '$[*] ? (@.key == "context-depot.error.category").value.stringValue') #>> '{}') AS error_category
                FROM otel.spans
                WHERE name = 'context-depot.mcp.call'
                  AND instrumentation_scope ->> 'name' = 'ContextDepot.ActivityRecords';

                CREATE VIEW otel.knowledge_returns AS
                SELECT e.trace_id, e.span_id, e.event_index, e.time_unix_nano, s.tool_name,
                       (jsonb_path_query_first(e.attributes, '$[*] ? (@.key == "context-depot.workspace.id").value.stringValue') #>> '{}') AS workspace_id,
                       (jsonb_path_query_first(e.attributes, '$[*] ? (@.key == "context-depot.knowledge.kind").value.stringValue') #>> '{}') AS knowledge_kind,
                       (jsonb_path_query_first(e.attributes, '$[*] ? (@.key == "context-depot.knowledge.id").value.stringValue') #>> '{}') AS knowledge_id,
                       (jsonb_path_query_first(e.attributes, '$[*] ? (@.key == "context-depot.knowledge.presentation").value.stringValue') #>> '{}') AS presentation,
                       ARRAY(SELECT jsonb_array_elements(
                           jsonb_path_query_first(e.attributes, '$[*] ? (@.key == "context-depot.knowledge.version_buckets").value.arrayValue.values')
                       ) ->> 'stringValue') AS version_buckets
                FROM otel.span_events e
                JOIN otel.activity_calls s USING (trace_id, span_id)
                WHERE e.name = 'context-depot.knowledge.returned';

                CREATE INDEX ix_span_events_knowledge_page ON otel.span_events (
                    (jsonb_path_query_first(attributes, '$[*] ? (@.key == "context-depot.workspace.id").value.stringValue') #>> '{}'),
                    (jsonb_path_query_first(attributes, '$[*] ? (@.key == "context-depot.knowledge.kind").value.stringValue') #>> '{}'),
                    (jsonb_path_query_first(attributes, '$[*] ? (@.key == "context-depot.knowledge.id").value.stringValue') #>> '{}'),
                    time_unix_nano DESC, trace_id DESC, span_id DESC, event_index DESC
                ) WHERE name = 'context-depot.knowledge.returned';
                """);

            migrationBuilder.InsertData(
                schema: "public",
                table: "application_settings",
                columns: new[] { "id", "key", "updated_at", "value" },
                columnTypes: new[] { "uuid", "text", "timestamp with time zone", "jsonb" },
                values: new object[,]
                {
                    { new Guid("01a230f4-0000-7000-8000-000000000001"), "ActivityRecords:CollectionEnabled",
                        new DateTimeOffset(2026, 11, 30, 6, 5, 26, TimeSpan.Zero), "false" },
                    { new Guid("01a230f4-0000-7000-8000-000000000002"), "ActivityRecords:IncludeKnowledgeDetails",
                        new DateTimeOffset(2026, 11, 30, 6, 5, 26, TimeSpan.Zero), "false" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP VIEW otel.knowledge_returns;
                DROP VIEW otel.activity_calls;
                DELETE FROM public.application_settings
                WHERE key IN ('ActivityRecords:CollectionEnabled', 'ActivityRecords:IncludeKnowledgeDetails')
                   OR starts_with(key, 'ActivityRecords:CollectionTransition:');
                """);

            migrationBuilder.DropTable(
                name: "knowledge_daily",
                schema: "otel");

            migrationBuilder.DropTable(
                name: "span_events",
                schema: "otel");

            migrationBuilder.DropTable(
                name: "spans",
                schema: "otel");
        }
    }
}
