using ContextDepot.Domain.ActivityRecords;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ContextDepot.Infrastructure.Configurations;

internal sealed class KnowledgeDailyConfiguration : IEntityTypeConfiguration<KnowledgeDaily>
{
    public void Configure(EntityTypeBuilder<KnowledgeDaily> entity)
    {
        entity.ToTable("knowledge_daily", "otel", table =>
        {
            table.HasCheckConstraint("ck_knowledge_daily_count", "served_count > 0 AND last_served_at_unix_nano >= 0");
            table.HasCheckConstraint("ck_knowledge_daily_dimension", $$"""
                (aggregate_level = '{{ActivityAggregateLevel.Overall.ToCode()}}' AND version_bucket = '{{ActivityCodes.AllVersions}}' AND (
                    (knowledge_kind = '{{ActivityContentKind.Context.ToCode()}}' AND presentation IN ('{{KnowledgePresentation.ContextResult.ToCode()}}', '{{KnowledgePresentation.ContextDetail.ToCode()}}')) OR
                    (knowledge_kind = '{{ActivityContentKind.Document.ToCode()}}' AND presentation IN ('{{KnowledgePresentation.Excerpt.ToCode()}}', '{{KnowledgePresentation.FullDocument.ToCode()}}'))))
                OR (aggregate_level = '{{ActivityAggregateLevel.Version.ToCode()}}' AND knowledge_kind = '{{ActivityContentKind.Document.ToCode()}}' AND presentation IN ('{{KnowledgePresentation.Excerpt.ToCode()}}', '{{KnowledgePresentation.FullDocument.ToCode()}}')
                    AND (version_bucket = '{{ActivityCodes.UnknownVersion}}' OR version_bucket ~ '^[a-f0-9]{64}$'))
                """);
        });
        entity.HasKey(x => x.Id).HasName("pk_knowledge_daily");
        entity.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(x => x.UtcDay).HasColumnName("utc_day");
        entity.Property(x => x.WorkspaceId).HasColumnName("workspace_id");
        entity.Property(x => x.ContentKind).HasColumnName("knowledge_kind");
        entity.Property(x => x.KnowledgeId).HasColumnName("knowledge_id");
        entity.Property(x => x.AggregateLevel).HasColumnName("aggregate_level");
        entity.Property(x => x.VersionBucket).HasColumnName("version_bucket");
        entity.Property(x => x.ToolName).HasColumnName("tool_name");
        entity.Property(x => x.Presentation).HasColumnName("presentation");
        entity.Property(x => x.ServedCount).HasColumnName("served_count");
        entity.Property(x => x.LastServedAtUnixNano).HasColumnName("last_served_at_unix_nano");
        entity.HasIndex(x => new { x.UtcDay, x.WorkspaceId, x.ContentKind, x.KnowledgeId,
            x.AggregateLevel, x.VersionBucket, x.ToolName, x.Presentation }).IsUnique().HasDatabaseName("ux_knowledge_daily_dimensions");
        entity.HasIndex(x => new { x.WorkspaceId, x.ContentKind, x.KnowledgeId, x.UtcDay })
            .HasDatabaseName("ix_knowledge_daily_knowledge_day");
    }
}
