using ContextDepot.Infrastructure.ActivityRecords;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ContextDepot.Infrastructure.Configurations;

internal sealed class ActivitySpanReadConfiguration : IEntityTypeConfiguration<ActivitySpanRead>
{
    public void Configure(EntityTypeBuilder<ActivitySpanRead> entity)
    {
        entity.HasNoKey().ToView("activity_calls", "otel");
        entity.Property(x => x.TraceId).HasColumnName("trace_id");
        entity.Property(x => x.SpanId).HasColumnName("span_id");
        entity.Property(x => x.AccessKeyId).HasColumnName("access_key_id");
        entity.Property(x => x.AgentSource).HasColumnName("agent_source");
        entity.Property(x => x.ToolName).HasColumnName("tool_name");
        entity.Property(x => x.StartTimeUnixNano).HasColumnName("start_time_unix_nano");
        entity.Property(x => x.EndTimeUnixNano).HasColumnName("end_time_unix_nano");
        entity.Property(x => x.Outcome).HasColumnName("outcome");
        entity.Property(x => x.ErrorCategory).HasColumnName("error_category");
    }
}
