using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ContextDepot.Infrastructure.Migrations;

/// <summary>Seed only the review settings. A deployment-specific key is protected after migration.</summary>
[DbContext(typeof(ContextDepotDbContext))]
[Migration("20261213090000_AddReviewEvidenceSettings")]
public sealed class AddReviewEvidenceSettings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            INSERT INTO public.application_settings (id, key, value, updated_at)
            VALUES ('019f59b0-e280-7820-8b13-5902f286e4f0', 'KnowledgeReview:AllowCaptureEvidence', 'false'::jsonb, CURRENT_TIMESTAMP),
                   ('019f59b0-e280-7820-8b13-5902f286e4f1', 'KnowledgeReview:FingerprintKey', '""'::jsonb, CURRENT_TIMESTAMP)
            ON CONFLICT (normalized_key) DO NOTHING;
            """);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            DELETE FROM public.application_settings
            WHERE normalized_key IN ('knowledgereview:allowcaptureevidence', 'knowledgereview:fingerprintkey');
            """);
}
