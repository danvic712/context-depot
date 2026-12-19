using ContextDepot.Application.Documents;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Application.Shared.Runtime.Contracts;
using ContextDepot.Application.Shared.Safety.Contracts;
using ContextDepot.Application.Workspaces;
using ContextDepot.Application.Workspaces.Contracts;
using ContextDepot.Application.Workspaces.Dtos;
using ContextDepot.Domain.Workspaces;
using Moq;

namespace ContextDepot.Application.Tests.Workspaces;

public sealed class WorkspaceAppServiceTests
{


    [Fact]
    public async Task Delete_requires_a_preview_revision_and_forwards_the_exact_target()
    {
        var id = Guid.NewGuid();
        var repository = new Mock<IWorkspaceRepository>(MockBehavior.Strict);
        repository.Setup(x => x.ListDocumentWriteKeysAsync(id, CancellationToken.None)).ReturnsAsync(Array.Empty<string>());
        repository.Setup(x => x.DeleteAsync(id, "reviewed", CancellationToken.None)).Returns(Task.CompletedTask);
        var service = CreateService(repository);
        var error = await Assert.ThrowsAsync<ContextDepotApplicationException>(
            () => service.DeleteAsync(id, "", CancellationToken.None));
        Assert.Equal(ApplicationErrorCodes.InvalidResourceQuery, error.ErrorCode);
        await service.DeleteAsync(id, "reviewed", CancellationToken.None);
        repository.Verify(x => x.DeleteAsync(id, "reviewed", CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task Preview_and_delete_reject_callers_without_unrestricted_management_access()
    {
        var id = Guid.NewGuid();
        var repository = new Mock<IWorkspaceRepository>(MockBehavior.Strict);
        var access = new Mock<IWorkspaceAccessContext>();
        access.SetupGet(x => x.HasUnrestrictedAccess).Returns(false);
        var service = CreateService(repository, access);
        var preview = await Assert.ThrowsAsync<ContextDepotApplicationException>(
            () => service.PreviewDeletionAsync(id, CancellationToken.None));
        var delete = await Assert.ThrowsAsync<ContextDepotApplicationException>(
            () => service.DeleteAsync(id, "reviewed", CancellationToken.None));
        Assert.Equal(ApplicationErrorCodes.SettingsForbidden, preview.ErrorCode);
        Assert.Equal(ApplicationErrorCodes.SettingsForbidden, delete.ErrorCode);
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Access_key_callers_cannot_manage_workspaces_even_with_unrestricted_scope()
    {
        var id = Guid.NewGuid();
        var repository = new Mock<IWorkspaceRepository>(MockBehavior.Strict);
        var access = new Mock<IWorkspaceAccessContext>();
        access.SetupGet(x => x.HasUnrestrictedAccess).Returns(true);
        access.SetupGet(x => x.AccessKeyId).Returns(Guid.NewGuid());
        var service = CreateService(repository, access);
        var error = await Assert.ThrowsAsync<ContextDepotApplicationException>(
            () => service.DeleteAsync(id, "reviewed", CancellationToken.None));
        Assert.Equal(ApplicationErrorCodes.SettingsForbidden, error.ErrorCode);
        repository.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(AggregateException))]
    public async Task Failed_canonical_file_removal_is_reported_as_a_workspace_write_failure(Type failure)
    {
        var id = Guid.NewGuid();
        var repository = new Mock<IWorkspaceRepository>();
        repository.Setup(x => x.ListDocumentWriteKeysAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(Array.Empty<string>());
        repository.Setup(x => x.DeleteAsync(id, "reviewed", It.IsAny<CancellationToken>()))
            .ThrowsAsync((Exception)Activator.CreateInstance(failure, "File in use")!);
        var service = CreateService(repository);
        var error = await Assert.ThrowsAsync<ContextDepotApplicationException>(
            () => service.DeleteAsync(id, "reviewed", CancellationToken.None));
        Assert.Equal(ApplicationErrorCodes.WorkspaceWriteFailed, error.ErrorCode);
    }

    [Fact]
    public async Task Missing_parent_is_reported_without_fallback_writes()
    {
        var repository = new Mock<IWorkspaceRepository>();
        repository.Setup(x => x.LoadEnsureSnapshotAsync(null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WorkspaceWriteSnapshot(null, null, [], new(null, true, true, true, 0, [])));
        var service = CreateService(repository);

        var exception = await Assert.ThrowsAsync<ContextDepotApplicationException>(() => service.UpsertAsync(new UpsertWorkspaceCommand("projects/context-depot", "ContextDepot"), CancellationToken.None));

        Assert.Equal(ApplicationErrorCodes.WorkspaceParentNotFound, exception.ErrorCode);
    }

    [Fact]
    public async Task Get_returns_the_repository_computed_full_path()
    {
        var workspace = new Workspace(Guid.CreateVersion7(), Guid.CreateVersion7(), "Context Depot", "context-depot", null, DateTimeOffset.UtcNow);
        var repository = new Mock<IWorkspaceRepository>();
        repository.Setup(x => x.GetByIdWithPathAsync(workspace.Id, It.IsAny<CancellationToken>())).ReturnsAsync(new WorkspacePathLookup(workspace, "projects/context-depot"));
        var service = CreateService(repository);

        var result = await service.GetAsync(workspace.Id, CancellationToken.None);

        Assert.Equal("projects/context-depot", result!.Path);
    }

    [Fact]
    public async Task Visible_choices_keep_display_names_paths_and_depot_scope()
    {
        var now = DateTimeOffset.UtcNow;
        var workspace = new Workspace(Guid.CreateVersion7(), Guid.CreateVersion7(), "项目笔记", "notes", null, now);
        var repository = new Mock<IWorkspaceRepository>(MockBehavior.Strict);
        using var cancellation = new CancellationTokenSource();
        repository.Setup(x => x.ListVisibleWithPathsAsync(cancellation.Token))
            .ReturnsAsync(new[] { new WorkspacePathLookup(workspace, "projects/notes") });

        var result = Assert.Single(await CreateService(repository).ListVisibleAsync(cancellation.Token));

        Assert.Equal(workspace.Id, result.Id);
        Assert.Equal("项目笔记", result.Name);
        Assert.Equal("projects/notes", result.Path);
        repository.Verify(x => x.ListVisibleWithPathsAsync(cancellation.Token), Times.Once);
        repository.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(" ", "{}", ApplicationErrorCodes.InvalidWorkspaceName)]
    [InlineData("Valid", "[]", ApplicationErrorCodes.InvalidWorkspaceMetadata)]
    [InlineData("Valid", "{", ApplicationErrorCodes.InvalidWorkspaceMetadata)]
    public async Task Invalid_details_are_rejected_before_either_write_mode_accesses_persistence(
        string name, string metadataJson, string errorCode)
    {
        var repository = new Mock<IWorkspaceRepository>(MockBehavior.Strict);
        var service = CreateService(repository);
        var upsertError = await Assert.ThrowsAsync<ContextDepotApplicationException>(() =>
            service.UpsertAsync(new("projects/context-depot", name, MetadataJson: metadataJson), default));
        var ensureError = await Assert.ThrowsAsync<ContextDepotApplicationException>(() =>
            service.EnsureAsync(new(new(WorkspaceSubjectType.Project, "context-depot"),
                "projects/context-depot", name, MetadataJson: metadataJson), default));

        Assert.Equal(errorCode, upsertError.ErrorCode);
        Assert.Equal(errorCode, ensureError.ErrorCode);
        repository.VerifyNoOtherCalls();
    }

    private static WorkspaceAppService CreateService(Mock<IWorkspaceRepository> repository)
    {
        var access = new Mock<IWorkspaceAccessContext>();
        access.SetupGet(x => x.HasUnrestrictedAccess).Returns(true);
        return CreateService(repository, access);
    }

    private static WorkspaceAppService CreateService(Mock<IWorkspaceRepository> repository, Mock<IWorkspaceAccessContext> access)
    {
        var safety = new Mock<ISourceSafetyService>();
        return new WorkspaceAppService(repository.Object, TimeProvider.System, safety.Object,
            new WorkspaceWriter(repository.Object, new Mock<IIdGenerator>().Object, new Mock<IWorkspaceAccessContext>().Object),
            access.Object, new DocumentWriteCoordinator());
    }
}
