using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ContextDepot.Infrastructure.Migrations;

/// <summary>Only unfinalized local captures participate in the background queue.</summary>
[DbContext(typeof(ContextDepotDbContext))]
[Migration("20261224090000_IndexPendingCaptureActivities")]
public sealed class IndexPendingCaptureActivities : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("CREATE INDEX ix_pending_capture_activity ON otel.span_events (time_unix_nano, trace_id, span_id) WHERE name = 'context-depot.capture.pending'");

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("DROP INDEX otel.ix_pending_capture_activity");
}
