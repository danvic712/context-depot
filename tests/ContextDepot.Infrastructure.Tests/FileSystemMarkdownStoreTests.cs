using ContextDepot.Infrastructure.Markdown;
using ContextDepot.Infrastructure.Options;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ContextDepot.Infrastructure.Tests;

public sealed class FileSystemMarkdownStoreTests
{
    [Fact]
    public async Task Concurrent_readiness_probes_preserve_existing_files()
    {
        var root = Path.Combine(Path.GetTempPath(), "context-depot-probe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var existing = Path.Combine(root, ".context-depot-ready");
            await File.WriteAllTextAsync(existing, "keep");
            var environment = new TestHostEnvironment { ContentRootPath = root };
            var store = new FileSystemMarkdownStore(environment,
                Microsoft.Extensions.Options.Options.Create(new MarkdownStoreOptions { MarkdownRoot = root }));

            var probes = await Task.WhenAll(Enumerable.Range(0, 20)
                .Select(_ => Task.Run(store.CanReadAndWrite)));

            Assert.All(probes, Assert.True);
            Assert.Equal("keep", await File.ReadAllTextAsync(existing));
            Assert.Single(Directory.GetFiles(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Delete_is_idempotent_and_scoped_to_workspace_and_validated_path()
    {
        var root = Path.Combine(Path.GetTempPath(), "context-depot-delete-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new FileSystemMarkdownStore(new TestHostEnvironment { ContentRootPath = root },
                Microsoft.Extensions.Options.Options.Create(new MarkdownStoreOptions { MarkdownRoot = root }));
            var workspacePath = $"workspaces/{Guid.CreateVersion7():N}/old.md";
            var otherPath = $"workspaces/{Guid.CreateVersion7():N}/old.md";
            await store.WriteAtomicAsync(workspacePath, "old", default);
            await store.WriteAtomicAsync(otherPath, "keep", default);
            await Assert.ThrowsAsync<ContextDepot.Application.Shared.Exceptions.ContextDepotApplicationException>(() =>
                store.DeleteAsync("../notes/old.md", default));
            using var canceled = new CancellationTokenSource(); canceled.Cancel();
            await Assert.ThrowsAsync<OperationCanceledException>(() => store.DeleteAsync(workspacePath, canceled.Token));
            Assert.NotNull(await store.GetAsync(workspacePath, default));
            await store.DeleteAsync(workspacePath, default);
            await store.DeleteAsync(workspacePath, default);
            Assert.Null(await store.GetAsync(workspacePath, default));
            Assert.Equal("keep", (await store.GetAsync(otherPath, default))!.Content);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Restart_resolves_staged_sources_from_workspace_existence(bool exists)
    {
        using var root = new TemporaryMarkdownRoot();
        var store = root.Store;
        var id = Guid.NewGuid();
        var path = $"workspaces/{id:N}/guide.md";
        await store.WriteAtomicAsync(path, "original", default);
        await store.WriteAtomicAsync("other/keep.md", "untouched", default);
        var files = new WorkspaceFileRemoval(store);
        var sources = new[] { await files.InspectAsync(path, default), await files.InspectAsync("missing.md", default) };
        var staged = await files.StageAsync(id, sources, default);
        Assert.False(await store.ExistsAsync(path, default));
        var restarted = new WorkspaceFileRemoval(store);
        await restarted.RecoverAsync(key =>
        {
            Assert.Equal(id, key);
            return Task.FromResult(exists);
        }, default);
        Assert.Equal(exists ? "original" : null, (await store.GetAsync(path, default))?.Content);
        Assert.False(Directory.Exists(staged));
        Assert.Equal("untouched", (await store.GetAsync("other/keep.md", default))?.Content);
        await restarted.RecoverAsync(_ => throw new InvalidOperationException(), default);
    }

    [Fact]
    public async Task External_edit_during_deletion_restores_all_files_and_keeps_new_bytes()
    {
        using var root = new TemporaryMarkdownRoot();
        var files = new WorkspaceFileRemoval(root.Store);
        await root.Store.WriteAtomicAsync("first.md", "first", default);
        await root.Store.WriteAtomicAsync("second.md", "before", default);
        var sources = new[] { await files.InspectAsync("first.md", default), await files.InspectAsync("second.md", default) };
        await root.Store.WriteAtomicAsync("second.md", "after", default);
        Assert.NotEqual(sources[1].Hash, (await files.InspectAsync("second.md", default)).Hash);
        var error = await Assert.ThrowsAsync<ContextDepot.Application.Shared.Exceptions.ContextDepotApplicationException>(
            () => files.StageAsync(Guid.NewGuid(), sources, default));
        Assert.Equal("WorkspaceConcurrencyConflict", error.ErrorCode);
        Assert.Equal("first", (await root.Store.GetAsync("first.md", default))?.Content);
        Assert.Equal("after", (await root.Store.GetAsync("second.md", default))?.Content);
    }

    private sealed class TemporaryMarkdownRoot : IDisposable
    {
        private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("cd-space-");
        public FileSystemMarkdownStore Store { get; }

        public TemporaryMarkdownRoot()
        {
            Store = new FileSystemMarkdownStore(new TestHostEnvironment { ContentRootPath = root.FullName },
                Microsoft.Extensions.Options.Options.Create(new MarkdownStoreOptions { MarkdownRoot = root.FullName }));
        }

        public void Dispose() => root.Delete(recursive: true);
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "ContextDepot.Infrastructure.Tests";
        public string ContentRootPath { get; set; } = string.Empty;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}
