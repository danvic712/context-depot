using ContextDepot.Domain.Reviews;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ContextDepot.Infrastructure.Configurations;

internal sealed class ReviewIssueConfiguration : IEntityTypeConfiguration<ReviewIssue>
{
    public void Configure(EntityTypeBuilder<ReviewIssue> e)
    {
        e.ToTable("knowledge_review_issues");
        e.HasKey(x => x.Id);
        e.Property(x => x.Id).HasColumnName("id");
        e.Property(x => x.WorkspaceId).HasColumnName("workspace_id");
        e.Property(x => x.Source).HasColumnName("source");
        e.Property(x => x.Kind).HasColumnName("kind");
        e.Property(x => x.Priority).HasColumnName("priority");
        e.Property(x => x.Fingerprint).HasColumnName("fingerprint");
        e.Property(x => x.Status).HasColumnName("status");
        e.Property(x => x.Version).HasColumnName("version");
        e.Property(x => x.CreatedAt).HasColumnName("created_at");
        e.Property(x => x.RemindAt).HasColumnName("remind_at");
        e.Property(x => x.ClosedAt).HasColumnName("closed_at");
        e.Property(x => x.SourceAccessKeyId).HasColumnName("source_access_key_id");
        e.Property(x => x.UserEventId).HasColumnName("user_event_id");
        e.Property(x => x.CandidateIndices).HasColumnName("candidate_indices");
        e.Property(x => x.EvidenceExpiresAt).HasColumnName("evidence_expires_at");
        e.Property(x => x.ConflictOrigin).HasColumnName("conflict_origin");
        e.Property(x => x.ComparisonStatus).HasColumnName("comparison_status");
        e.Property(x => x.ObsoleteReason).HasColumnName("obsolete_reason");

        e.Property(x => x.Version).IsConcurrencyToken();
        e.HasIndex(x => new { x.WorkspaceId, x.Fingerprint }).IsUnique();
        e.HasIndex(x => new { x.WorkspaceId, x.Status, x.RemindAt, x.Id });
        e.HasOne(x => x.Workspace).WithMany().HasForeignKey(x => x.WorkspaceId).OnDelete(DeleteBehavior.Cascade);
    }
}
