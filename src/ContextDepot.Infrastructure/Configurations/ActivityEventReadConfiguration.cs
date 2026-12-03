using ContextDepot.Infrastructure.ActivityRecords;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ContextDepot.Infrastructure.Configurations;

internal sealed class ActivityEventReadConfiguration : IEntityTypeConfiguration<ActivityEventRead>
{
    public void Configure(EntityTypeBuilder<ActivityEventRead> entity)
    {
        entity.HasNoKey().ToView("knowledge_returns", "otel");
        entity.Property(x => x.TraceId).HasColumnName("trace_id");
        entity.Property(x => x.SpanId).HasColumnName("span_id");
        entity.Property(x => x.EventIndex).HasColumnName("event_index");
        entity.Property(x => x.TimeUnixNano).HasColumnName("time_unix_nano");
        entity.Property(x => x.WorkspaceId).HasColumnName("workspace_id");
        entity.Property(x => x.KnowledgeId).HasColumnName("knowledge_id");
        entity.Property(x => x.KnowledgeKind).HasColumnName("knowledge_kind");
        entity.Property(x => x.ToolName).HasColumnName("tool_name");
        entity.Property(x => x.Presentation).HasColumnName("presentation");
        entity.Property(x => x.VersionBuckets).HasColumnName("version_buckets");
    }
}
