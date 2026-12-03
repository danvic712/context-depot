using ContextDepot.Domain.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ContextDepot.Infrastructure.Configurations;

internal sealed class OtlpSpanEventConfiguration : IEntityTypeConfiguration<OtlpSpanEvent>
{
    public void Configure(EntityTypeBuilder<OtlpSpanEvent> entity)
    {
        entity.ToTable("span_events", "otel", table =>
        {
            table.HasCheckConstraint("ck_span_events_index_time", "event_index >= 0 AND time_unix_nano >= 0");
            table.HasCheckConstraint("ck_span_events_count", "dropped_attributes_count BETWEEN 0 AND 4294967295");
            table.HasCheckConstraint("ck_span_events_json_shape", "jsonb_typeof(attributes) = 'array'");
        });
        entity.HasKey(x => new { x.TraceId, x.SpanId, x.EventIndex }).HasName("pk_span_events");
        entity.Property(x => x.TraceId).HasColumnName("trace_id");
        entity.Property(x => x.SpanId).HasColumnName("span_id");
        entity.Property(x => x.EventIndex).HasColumnName("event_index");
        entity.Property(x => x.TimeUnixNano).HasColumnName("time_unix_nano");
        entity.Property(x => x.Name).HasColumnName("name");
        entity.Property(x => x.Attributes).HasColumnName("attributes").HasColumnType("jsonb").HasDefaultValueSql("'[]'::jsonb");
        entity.Property(x => x.DroppedAttributesCount).HasColumnName("dropped_attributes_count").HasDefaultValue(0L);
        entity.HasOne<OtlpSpan>().WithMany().HasForeignKey(x => new { x.TraceId, x.SpanId })
            .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_span_events_spans");
        entity.HasIndex(x => new { x.TraceId, x.SpanId, x.TimeUnixNano, x.EventIndex }).IsDescending(false, false, true, true)
            .HasDatabaseName("ix_span_events_span_page");
    }
}
