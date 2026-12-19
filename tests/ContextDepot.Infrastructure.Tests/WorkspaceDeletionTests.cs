using ContextDepot.Domain.Workspaces;
using ContextDepot.Infrastructure.Access;
using Microsoft.EntityFrameworkCore;

namespace ContextDepot.Infrastructure.Tests;

public sealed class WorkspaceDeletionTests
{
    [Fact]
    public void Only_installation_and_reviews_use_implicit_workspace_cleanup()
    {
        var options = new DbContextOptionsBuilder<ContextDepotDbContext>().UseNpgsql().Options;
        using var db = new ContextDepotDbContext(options, new WorkspaceAccessContext());
        var references = db.Model.FindEntityType(typeof(Workspace))!.GetReferencingForeignKeys();
        var unprotected = references.Where(fk => fk.DeleteBehavior is not (DeleteBehavior.Restrict or DeleteBehavior.NoAction))
            .Select(fk => fk.DeclaringEntityType.ClrType.Name).Order().ToArray();
        Assert.Equal(["InstallationState", "ReviewIssue"], unprotected);
    }
}
