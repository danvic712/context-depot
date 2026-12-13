using ContextDepot.Domain.Reviews;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ContextDepot.Infrastructure.Configurations;

internal sealed class ReviewActionConfiguration : IEntityTypeConfiguration<ReviewAction>
{
    public void Configure(EntityTypeBuilder<ReviewAction> e)
    {
        e.ToTable("knowledge_review_actions");
        e.HasKey(x => x.Id);
        e.Property(x => x.Id).ValueGeneratedNever().HasColumnName("id");
        e.Property(x => x.IssueId).HasColumnName("issue_id");
        e.Property(x => x.RequestId).HasColumnName("request_id");
        e.Property(x => x.CommandHash).HasColumnName("command_hash");
        e.Property(x => x.Actor).HasColumnName("actor");
        e.Property(x => x.Action).HasColumnName("action");
        e.Property(x => x.ActedAt).HasColumnName("acted_at");
        e.Property(x => x.TargetId).HasColumnName("target_id");
        e.Property(x => x.ResultContextId).HasColumnName("result_context_id");
        e.Property(x => x.ResultStatus).HasColumnName("result_status");
        e.Property(x => x.ResultVersion).HasColumnName("result_version");
        e.Property(x => x.RemindAt).HasColumnName("remind_at");

        e.HasIndex(x => new { x.IssueId, x.RequestId }).IsUnique();
        e.HasIndex(x => new { x.IssueId, x.ActedAt });
        e.HasOne<ReviewIssue>().WithMany(x => x.Actions).HasForeignKey(x => x.IssueId).OnDelete(DeleteBehavior.Cascade);
    }
}
