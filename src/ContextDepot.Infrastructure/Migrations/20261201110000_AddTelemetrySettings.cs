using Microsoft.EntityFrameworkCore.Migrations;

namespace ContextDepot.Infrastructure.Migrations;

// Data-only migration: explicit store types are sufficient; the model snapshot is unchanged.
public sealed partial class AddTelemetrySettings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        var seededAt = new DateTimeOffset(2026, 12, 1, 11, 0, 0, TimeSpan.Zero);
        migrationBuilder.InsertData(schema: "public", table: "application_settings",
            columns: ["id", "key", "updated_at", "value"], columnTypes: ["uuid", "text", "timestamp with time zone", "jsonb"],
            values: new object[,]
            {
                { new Guid("01a230f4-0000-7000-8000-000000000003"), "Telemetry:Enabled", seededAt, "false" },
                { new Guid("01a230f4-0000-7000-8000-000000000004"), "Telemetry:Endpoint", seededAt, "\"\"" },
                { new Guid("01a230f4-0000-7000-8000-000000000005"), "Telemetry:TracesEnabled", seededAt, "true" },
                { new Guid("01a230f4-0000-7000-8000-000000000006"), "Telemetry:MetricsEnabled", seededAt, "true" },
                { new Guid("01a230f4-0000-7000-8000-000000000007"), "Telemetry:Revision", seededAt, "0" },
                { new Guid("01a230f4-0000-7000-8000-000000000008"), "Telemetry:ProtectedCredential", seededAt, "\"\"" }
            });
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DeleteData(schema: "public", table: "application_settings", keyColumn: "id", keyColumnType: "uuid",
            keyValues: new object[]
            {
                new Guid("01a230f4-0000-7000-8000-000000000003"), new Guid("01a230f4-0000-7000-8000-000000000004"),
                new Guid("01a230f4-0000-7000-8000-000000000005"), new Guid("01a230f4-0000-7000-8000-000000000006"),
                new Guid("01a230f4-0000-7000-8000-000000000007"), new Guid("01a230f4-0000-7000-8000-000000000008")
            });
}
