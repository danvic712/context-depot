using ContextDepot.Domain.ActivityRecords;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ContextDepot.Infrastructure.Configurations;

internal sealed class AgentCallConfiguration : IEntityTypeConfiguration<AgentCall>
{
    public void Configure(EntityTypeBuilder<AgentCall> entity)
    {
        entity.ToTable("agent_calls", table =>
        {
            table.HasCheckConstraint("ck_agent_calls_duration", "duration_ms >= 0");
            table.HasCheckConstraint("ck_agent_calls_outcome", $"outcome IN ('{ActivityOutcome.Succeeded.ToCode()}', '{ActivityOutcome.Failed.ToCode()}', '{ActivityOutcome.Canceled.ToCode()}')");
            table.HasCheckConstraint("ck_agent_calls_error_category", $"""
                error_category IS NULL OR (outcome = '{ActivityOutcome.Failed.ToCode()}' AND
                    error_category IN ('{ActivityFailureCategory.InvalidArgument.ToCode()}', '{ActivityFailureCategory.WorkspaceDenied.ToCode()}', '{ActivityFailureCategory.NotFound.ToCode()}', '{ActivityFailureCategory.Conflict.ToCode()}', '{ActivityFailureCategory.ToolError.ToCode()}'))
                """);
            table.HasCheckConstraint("ck_agent_calls_agent_source", $"agent_source IS NULL OR (agent_source ~ '^[a-z0-9][a-z0-9._-]{{0,63}}$' AND agent_source <> '{ActivityCodes.UnknownSource}')");
        });
        entity.HasKey(x => x.Id).HasName("pk_agent_calls");
        entity.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(x => x.AccessKeyId).HasColumnName("access_key_id");
        entity.Property(x => x.AgentSource).HasColumnName("agent_source").HasMaxLength(64);
        entity.Property(x => x.ToolName).HasColumnName("tool_name");
        entity.Property(x => x.StartedAt).HasColumnName("started_at");
        entity.Property(x => x.DurationMs).HasColumnName("duration_ms");
        entity.Property(x => x.Outcome).HasColumnName("outcome");
        entity.Property(x => x.ErrorCategory).HasColumnName("error_category");
        entity.HasIndex(x => new { x.StartedAt, x.Id }).HasDatabaseName("ix_agent_calls_started_at_id");
    }
}
