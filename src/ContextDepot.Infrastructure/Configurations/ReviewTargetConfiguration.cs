using ContextDepot.Domain.Reviews;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ContextDepot.Infrastructure.Configurations;

internal sealed class ReviewTargetConfiguration : IEntityTypeConfiguration<ReviewTarget>
{
    public void Configure(EntityTypeBuilder<ReviewTarget> e)
    {
        e.ToTable("knowledge_review_targets");
        e.HasKey(x => x.Id);
        e.Property(x => x.Id).HasColumnName("id");
        e.Property(x => x.WorkspaceId).HasColumnName("workspace_id");
        e.Property(x => x.IssueId).HasColumnName("issue_id");
        e.Property(x => x.ContextId).HasColumnName("context_id");
        e.Property(x => x.SnapshotHash).HasColumnName("snapshot_hash");

        e.HasIndex(x => new { x.IssueId, x.ContextId }).IsUnique();
        e.HasIndex(x => new { x.WorkspaceId, x.ContextId });
        e.HasOne<ReviewIssue>().WithMany(x => x.Targets).HasForeignKey(x => new { x.IssueId, x.WorkspaceId })
            .HasPrincipalKey(x => new { x.Id, x.WorkspaceId }).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(x => x.Context).WithMany().HasForeignKey(x => new { x.ContextId, x.WorkspaceId })
            .HasPrincipalKey(x => new { x.Id, x.WorkspaceId }).OnDelete(DeleteBehavior.Cascade);
    }
}
