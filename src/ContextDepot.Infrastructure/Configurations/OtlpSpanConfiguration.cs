using ContextDepot.Application.ActivityRecords;
using ContextDepot.Domain.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ContextDepot.Infrastructure.Configurations;

internal sealed class OtlpSpanConfiguration : IEntityTypeConfiguration<OtlpSpan>
{
    public void Configure(EntityTypeBuilder<OtlpSpan> entity)
    {
        entity.ToTable("spans", "otel", table =>
        {
            table.HasCheckConstraint("ck_spans_ids", $"{ValidId("trace_id", 16)} AND {ValidId("span_id", 8)} AND (parent_span_id IS NULL OR ({ValidId("parent_span_id", 8)}))");
            table.HasCheckConstraint("ck_spans_time", "start_time_unix_nano >= 0 AND end_time_unix_nano >= start_time_unix_nano");
            table.HasCheckConstraint("ck_spans_kind", "kind BETWEEN 0 AND 5");
            table.HasCheckConstraint("ck_spans_counts", "dropped_attributes_count BETWEEN 0 AND 4294967295 AND dropped_events_count BETWEEN 0 AND 4294967295");
            table.HasCheckConstraint("ck_spans_json_shapes", "jsonb_typeof(resource) = 'object' AND jsonb_typeof(instrumentation_scope) = 'object' AND (status IS NULL OR jsonb_typeof(status) = 'object') AND jsonb_typeof(attributes) = 'array'");
        });
        entity.Ignore(x => x.Events);
        entity.HasKey(x => new { x.TraceId, x.SpanId }).HasName("pk_spans");
        entity.Property(x => x.TraceId).HasColumnName("trace_id");
        entity.Property(x => x.SpanId).HasColumnName("span_id");
        entity.Property(x => x.ParentSpanId).HasColumnName("parent_span_id");
        entity.Property(x => x.Resource).HasColumnName("resource").HasColumnType("jsonb");
        entity.Property(x => x.InstrumentationScope).HasColumnName("instrumentation_scope").HasColumnType("jsonb");
        entity.Property(x => x.Name).HasColumnName("name");
        entity.Property(x => x.Kind).HasColumnName("kind");
        entity.Property(x => x.StartTimeUnixNano).HasColumnName("start_time_unix_nano");
        entity.Property(x => x.EndTimeUnixNano).HasColumnName("end_time_unix_nano");
        entity.Property(x => x.Status).HasColumnName("status").HasColumnType("jsonb");
        entity.Property(x => x.Attributes).HasColumnName("attributes").HasColumnType("jsonb").HasDefaultValueSql("'[]'::jsonb");
        entity.Property(x => x.DroppedAttributesCount).HasColumnName("dropped_attributes_count").HasDefaultValue(0L);
        entity.Property(x => x.DroppedEventsCount).HasColumnName("dropped_events_count").HasDefaultValue(0L);
        entity.HasIndex(x => new { x.StartTimeUnixNano, x.TraceId, x.SpanId }).IsDescending(true, true, true)
            .HasFilter($"name = '{ActivityTelemetry.CallName}'").HasDatabaseName("ix_spans_activity_page");
    }

    private static string ValidId(string column, int bytes) =>
        $"octet_length({column}) = {bytes} AND {column} <> decode('{new string('0', bytes * 2)}', 'hex')";
}
