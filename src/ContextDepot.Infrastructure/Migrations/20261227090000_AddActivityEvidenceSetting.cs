using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ContextDepot.Infrastructure.Migrations;

/// <summary>Seed the independent activity evidence permission without enabling it.</summary>
[DbContext(typeof(ContextDepotDbContext))]
[Migration("20261227090000_AddActivityEvidenceSetting")]
public sealed class AddActivityEvidenceSetting : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            INSERT INTO public.application_settings (id, key, value, updated_at)
            VALUES ('019f59b0-e280-7820-8b13-5902f286e4f9', 'AgentSessions:AllowActivityEvidence', 'false'::jsonb, CURRENT_TIMESTAMP)
            ON CONFLICT (normalized_key) DO NOTHING;
            """);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            DELETE FROM public.application_settings WHERE id = '019f59b0-e280-7820-8b13-5902f286e4f9' AND key = 'AgentSessions:AllowActivityEvidence';
            """);
}
