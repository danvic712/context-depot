using ContextDepot.Domain.Workspaces;
using ContextDepot.Infrastructure.Access;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ContextDepot.Infrastructure.Tests;

public sealed class WorkspaceAccessGrantQueryFilterTests
{
    [Fact]
    public void ModelHasConsistentRequiredNavigationQueryFilters()
    {
        var options = new DbContextOptionsBuilder<ContextDepotDbContext>()
            .UseNpgsql("Host=127.0.0.1;Database=model_validation")
            .ConfigureWarnings(warnings => warnings.Throw(CoreEventId.PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning))
            .Options;
        using var db = new ContextDepotDbContext(options, new WorkspaceAccessContext());
        Assert.NotNull(db.Model.FindEntityType(typeof(WorkspaceAccessGrant)));
    }
}
