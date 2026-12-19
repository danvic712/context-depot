using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ContextDepot.Infrastructure.Migrations;

/// <summary>Index repair fills the optional input fingerprint in bounded pages.</summary>
[DbContext(typeof(ContextDepotDbContext))]
[Migration("20261217090000_AddCaptureFingerprint")]
public sealed class AddCaptureFingerprint : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>("capture_fingerprint", "context_items", type: "text", nullable: true);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn("capture_fingerprint", "context_items");
}
