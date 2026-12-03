using ContextDepot.Domain.ActivityRecords;
using ContextDepot.Domain.Telemetry;
using ContextDepot.Application.Shared.Runtime.Contracts;
using ContextDepot.Domain.AgentSessions;
using ContextDepot.Domain.Contexts;
using ContextDepot.Domain.Access;
using ContextDepot.Domain.Documents;
using ContextDepot.Domain.Inferences;
using ContextDepot.Domain.Settings;
using ContextDepot.Domain.Setup;
using ContextDepot.Domain.Workspaces;
using ContextDepot.Infrastructure.RuntimeConfiguration;
using Microsoft.EntityFrameworkCore;

namespace ContextDepot.Infrastructure;

public sealed class ContextDepotDbContext(
    DbContextOptions<ContextDepotDbContext> options,
    IWorkspaceAccessContext workspaceAccessContext)
    : DbContext(options)
{
    public bool HasUnrestrictedWorkspaceAccess => workspaceAccessContext.HasUnrestrictedAccess;

    public IReadOnlyList<Guid> AccessibleWorkspaceIds => workspaceAccessContext.WorkspaceIds;

    public IReadOnlyList<Guid> NavigableWorkspaceIds => workspaceAccessContext.NavigableWorkspaceIds;

    public Guid? CurrentAccessKeyId => workspaceAccessContext.AccessKeyId;

    public DbSet<AgentSession> AgentSessions => Set<AgentSession>();

    public DbSet<SessionCaptureEvent> SessionCaptureEvents => Set<SessionCaptureEvent>();

    public DbSet<SessionCaptureTurnRoute> SessionCaptureTurnRoutes => Set<SessionCaptureTurnRoute>();
    public DbSet<SessionCaptureInboxEvent> SessionCaptureInboxEvents => Set<SessionCaptureInboxEvent>();
    public DbSet<ContextCaptureEvidence> ContextCaptureEvidence => Set<ContextCaptureEvidence>();

    public DbSet<AccessKey> AccessKeys => Set<AccessKey>();

    public DbSet<WorkspaceAccessGrant> WorkspaceAccessGrants => Set<WorkspaceAccessGrant>();

    public DbSet<Workspace> Workspaces => Set<Workspace>();

    public DbSet<WorkspaceSubjectBinding> WorkspaceSubjectBindings => Set<WorkspaceSubjectBinding>();

    public DbSet<ContextItem> ContextItems => Set<ContextItem>();

    public DbSet<Document> Documents => Set<Document>();

    public DbSet<DocumentChunk> DocumentChunks => Set<DocumentChunk>();

    public DbSet<ApplicationSetting> ApplicationSettings => Set<ApplicationSetting>();

    public DbSet<InstallationState> InstallationStates => Set<InstallationState>();

    public DbSet<InferenceProvider> InferenceProviders => Set<InferenceProvider>();

    public DbSet<InferenceRoute> InferenceRoutes => Set<InferenceRoute>();

    internal DbSet<OtlpSpan> Spans => Set<OtlpSpan>();

    internal DbSet<OtlpSpanEvent> SpanEvents => Set<OtlpSpanEvent>();

    internal DbSet<KnowledgeDaily> KnowledgeDaily => Set<KnowledgeDaily>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("public");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ContextDepotDbContext).Assembly);
        modelBuilder.Entity<Workspace>()
            .HasQueryFilter(workspace =>
                HasUnrestrictedWorkspaceAccess || NavigableWorkspaceIds.Contains(workspace.Id));
        modelBuilder.Entity<WorkspaceSubjectBinding>()
            .HasQueryFilter(binding => HasUnrestrictedWorkspaceAccess || AccessibleWorkspaceIds.Contains(binding.WorkspaceId));
        modelBuilder.Entity<AgentSession>()
            .HasQueryFilter(session => HasUnrestrictedWorkspaceAccess ||
                (session.AccessKeyId == CurrentAccessKeyId && AccessibleWorkspaceIds.Contains(session.WorkspaceId)));
        modelBuilder.Entity<SessionCaptureEvent>()
            .HasQueryFilter(message => HasUnrestrictedWorkspaceAccess ||
                (message.AccessKeyId == CurrentAccessKeyId && AccessibleWorkspaceIds.Contains(message.WorkspaceId)));
        modelBuilder.Entity<SessionCaptureTurnRoute>().HasQueryFilter(x => HasUnrestrictedWorkspaceAccess || x.AccessKeyId == CurrentAccessKeyId);
        modelBuilder.Entity<SessionCaptureInboxEvent>().HasQueryFilter(x => HasUnrestrictedWorkspaceAccess || x.AccessKeyId == CurrentAccessKeyId);
        modelBuilder.Entity<ContextCaptureEvidence>().HasQueryFilter(x => HasUnrestrictedWorkspaceAccess || AccessibleWorkspaceIds.Contains(x.WorkspaceId));
        modelBuilder.Entity<ContextItem>()
            .HasQueryFilter(context =>
                HasUnrestrictedWorkspaceAccess || AccessibleWorkspaceIds.Contains(context.WorkspaceId));
        modelBuilder.Entity<WorkspaceAccessGrant>()
            .HasQueryFilter(grant =>
                HasUnrestrictedWorkspaceAccess || NavigableWorkspaceIds.Contains(grant.WorkspaceId));
        modelBuilder.Entity<Document>()
            .HasQueryFilter(document =>
                HasUnrestrictedWorkspaceAccess || AccessibleWorkspaceIds.Contains(document.WorkspaceId));
        modelBuilder.Entity<DocumentChunk>()
            .HasQueryFilter(chunk =>
                HasUnrestrictedWorkspaceAccess || AccessibleWorkspaceIds.Contains(chunk.WorkspaceId));
    }
}
