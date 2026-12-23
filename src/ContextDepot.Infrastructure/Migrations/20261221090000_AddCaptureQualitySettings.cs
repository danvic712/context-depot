using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ContextDepot.Infrastructure.Migrations;

/// <summary>Seed the seven capture experiments without changing existing values.</summary>
[DbContext(typeof(ContextDepotDbContext))]
[Migration("20261221090000_AddCaptureQualitySettings")]
public sealed class AddCaptureQualitySettings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            INSERT INTO public.application_settings (id, key, value, updated_at)
            VALUES
                ('019f59b0-e280-7820-8b13-5902f286e4f2', 'AgentSessions:EnableInlineProjectRouting', 'false'::jsonb, CURRENT_TIMESTAMP),
                ('019f59b0-e280-7820-8b13-5902f286e4f3', 'AgentSessions:EnableShortSummaries', 'false'::jsonb, CURRENT_TIMESTAMP),
                ('019f59b0-e280-7820-8b13-5902f286e4f4', 'AgentSessions:EnableDecisionReview', 'false'::jsonb, CURRENT_TIMESTAMP),
                ('019f59b0-e280-7820-8b13-5902f286e4f5', 'AgentSessions:EnableQuoteRecovery', 'false'::jsonb, CURRENT_TIMESTAMP),
                ('019f59b0-e280-7820-8b13-5902f286e4f6', 'AgentSessions:EnableEvidenceIds', 'false'::jsonb, CURRENT_TIMESTAMP),
                ('019f59b0-e280-7820-8b13-5902f286e4f7', 'AgentSessions:EnableIndependentAttributes', 'false'::jsonb, CURRENT_TIMESTAMP),
                ('019f59b0-e280-7820-8b13-5902f286e4f8', 'AgentSessions:EnableVectorGapRecovery', 'false'::jsonb, CURRENT_TIMESTAMP)
            ON CONFLICT (normalized_key) DO UPDATE SET key = EXCLUDED.key;
            """);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            DELETE FROM public.application_settings
            WHERE (id, normalized_key) IN (
                ('019f59b0-e280-7820-8b13-5902f286e4f2'::uuid, 'agentsessions:enableinlineprojectrouting'),
                ('019f59b0-e280-7820-8b13-5902f286e4f3'::uuid, 'agentsessions:enableshortsummaries'),
                ('019f59b0-e280-7820-8b13-5902f286e4f4'::uuid, 'agentsessions:enabledecisionreview'),
                ('019f59b0-e280-7820-8b13-5902f286e4f5'::uuid, 'agentsessions:enablequoterecovery'),
                ('019f59b0-e280-7820-8b13-5902f286e4f6'::uuid, 'agentsessions:enableevidenceids'),
                ('019f59b0-e280-7820-8b13-5902f286e4f7'::uuid, 'agentsessions:enableindependentattributes'),
                ('019f59b0-e280-7820-8b13-5902f286e4f8'::uuid, 'agentsessions:enablevectorgaprecovery')
            );
            """);
}
