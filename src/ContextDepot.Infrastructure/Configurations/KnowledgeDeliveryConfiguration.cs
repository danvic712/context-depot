using ContextDepot.Domain.ActivityRecords;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ContextDepot.Infrastructure.Configurations;

internal sealed class KnowledgeDeliveryConfiguration : IEntityTypeConfiguration<KnowledgeDeliveryRecord>
{
    public void Configure(EntityTypeBuilder<KnowledgeDeliveryRecord> entity)
    {
        entity.ToTable("knowledge_deliveries", table =>
        {
            table.HasCheckConstraint("ck_knowledge_deliveries_one_knowledge_id", "(context_item_id IS NULL) <> (document_id IS NULL)");
            table.HasCheckConstraint("ck_knowledge_deliveries_presentation_versions", $$"""
                (context_item_id IS NOT NULL AND presentation IN ('{{KnowledgePresentation.ContextResult.ToCode()}}', '{{KnowledgePresentation.ContextDetail.ToCode()}}') AND cardinality(version_buckets) = 0)
                OR (document_id IS NOT NULL AND presentation IN ('{{KnowledgePresentation.Excerpt.ToCode()}}', '{{KnowledgePresentation.FullDocument.ToCode()}}') AND array_ndims(version_buckets) = 1
                    AND cardinality(version_buckets) > 0 AND array_position(version_buckets, NULL) IS NULL
                    AND NOT jsonb_path_exists(to_jsonb(version_buckets),
                        '$[*] ? (!(@ like_regex "^({{ActivityCodes.UnknownVersion}}|[0-9a-f]{64})$"))'))
                """);
        });
        entity.HasKey(x => x.Id).HasName("pk_knowledge_deliveries");
        entity.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(x => x.CallId).HasColumnName("call_id");
        entity.Property(x => x.WorkspaceId).HasColumnName("workspace_id");
        entity.Property(x => x.ContextItemId).HasColumnName("context_item_id");
        entity.Property(x => x.DocumentId).HasColumnName("document_id");
        entity.Property(x => x.Presentation).HasColumnName("presentation");
        entity.Property(x => x.ServedAt).HasColumnName("served_at");
        entity.Property(x => x.VersionBuckets).HasColumnName("version_buckets").HasColumnType("text[]");
        entity.HasOne<AgentCall>().WithMany().HasForeignKey(x => x.CallId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_knowledge_deliveries_agent_calls");
        entity.HasIndex(x => new { x.CallId, x.WorkspaceId, x.ContextItemId }).IsUnique()
            .HasFilter("context_item_id IS NOT NULL").HasDatabaseName("ux_knowledge_deliveries_call_context");
        entity.HasIndex(x => new { x.CallId, x.WorkspaceId, x.DocumentId }).IsUnique()
            .HasFilter("document_id IS NOT NULL").HasDatabaseName("ux_knowledge_deliveries_call_document");
        entity.HasIndex(x => new { x.CallId, x.ServedAt, x.Id }).HasDatabaseName("ix_knowledge_deliveries_call_served_at_id");
        entity.HasIndex(x => new { x.WorkspaceId, x.ContextItemId, x.ServedAt, x.Id })
            .HasFilter("context_item_id IS NOT NULL").HasDatabaseName("ix_knowledge_deliveries_context_served_at_id");
        entity.HasIndex(x => new { x.WorkspaceId, x.DocumentId, x.ServedAt, x.Id })
            .HasFilter("document_id IS NOT NULL").HasDatabaseName("ix_knowledge_deliveries_document_served_at_id");
        entity.HasIndex(x => x.ServedAt).HasDatabaseName("ix_knowledge_deliveries_served_at");
    }
}
