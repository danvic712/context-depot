using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Infrastructure.Repositories;
using ContextDepot.Infrastructure.Access;
using ContextDepot.Domain.Workspaces;
using ContextDepot.Domain.Documents;
using Microsoft.EntityFrameworkCore;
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

    [Theory]
    [InlineData("success")]
    [InlineData("commit failure")]
    [InlineData("occupied")]
    [InlineData("changed")]
    public async Task Transfer_preserves_bytes_and_does_not_replace_another_file(string scenario)
    {
        using var root = new TemporaryMarkdownRoot();
        var store = root.Store;
        const string from = "source/docs/test.md", to = "target/docs/test.md";
        await store.WriteAtomicAsync(from, "原文", default);
        if (scenario == "occupied") await store.WriteAtomicAsync(to, "other", default);
        var hash = (await store.GetAsync(from, default))!.ContentHash;
        var commits = 0;
        Task Commit()
        {
            commits++;
            if (scenario == "commit failure") throw new IOException();
            return Task.CompletedTask;
        }
        Task Move() => new MarkdownTransfer(store).MoveAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            from, to, scenario == "changed" ? "stale" : hash, Commit, default);
        if (scenario == "success") await Move();
        else if (scenario == "commit failure") await Assert.ThrowsAsync<IOException>(Move);
        else await Assert.ThrowsAsync<ContextDepot.Application.Shared.Exceptions.ContextDepotApplicationException>(Move);
        Assert.Equal(scenario is "success" or "commit failure" ? 1 : 0, commits);
        Assert.Equal(scenario == "success" ? null : "原文", (await store.GetAsync(from, default))?.Content);
        Assert.Equal(scenario == "success" ? "原文" : scenario == "occupied" ? "other" : null,
            (await store.GetAsync(to, default))?.Content);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Transfer_restart_uses_committed_owner(bool committed)
    {
        using var root = new TemporaryMarkdownRoot();
        var store = root.Store;
        const string from = "source/test.md", to = "target/test.md";
        await store.WriteAtomicAsync(from, "original", default);
        var hash = (await store.GetAsync(from, default))!.ContentHash;
        Directory.CreateDirectory(store.ResolvePath("target"));
        File.Move(store.ResolvePath(from), store.ResolvePath(to));
        var journal = Directory.CreateDirectory(store.ResolvePath(".document-moves"));
        var source = Guid.NewGuid(); var target = Guid.NewGuid();
        var name = $"{Guid.NewGuid():N}.{source:N}.{target:N}.pending";
        await File.WriteAllTextAsync(Path.Combine(journal.FullName, name), System.Text.Json.JsonSerializer.Serialize(new { From = from, To = to, Hash = hash }));
        await new MarkdownTransfer(store).RecoverAsync((_, _, _) =>
            Task.FromResult<(string, string, string, Guid)?>((from, to, hash, committed ? target : source)), default);
        Assert.Equal(committed, await store.ExistsAsync(to, default));
        Assert.Equal(!committed, await store.ExistsAsync(from, default));
        Assert.Empty(journal.GetFiles());
    }

    [Theory]
    [InlineData("committed")]
    [InlineData("rolled back")]
    [InlineData("unknown")]
    public async Task Lost_reply_is_resolved_or_both_paths_are_reserved(string outcome)
    {
        using var root = new TemporaryMarkdownRoot();
        var store = root.Store;
        var source = Guid.NewGuid();
        var target = Guid.NewGuid();
        const string a = "a/n.md", b = "b/n.md";
        await store.WriteAtomicAsync(a, "original", default);
        var hash = (await store.GetAsync(a, default))!.ContentHash;
        var journal = store.ResolvePath(".document-moves");
        var path = store.ResolvePath(b);
        Task Move() => new MarkdownTransfer(store).MoveAsync(Guid.NewGuid(), source, target, a, b, hash,
            () => throw new Npgsql.NpgsqlException("lost"), default,
            () => Task.FromResult<Guid?>(outcome == "unknown" ? null : outcome == "committed" ? target : source));
        if (outcome == "committed") await Move();
        else if (outcome == "unknown") await Assert.ThrowsAsync<ContextDepot.Application.Shared.Exceptions.ContextDepotApplicationException>(Move);
        else await Assert.ThrowsAsync<Npgsql.NpgsqlException>(Move);
        if (outcome == "unknown")
        {
            Assert.Single(Directory.GetFiles(journal));
            foreach (var name in new[] { a, b })
                await Assert.ThrowsAsync<ContextDepot.Application.Shared.Exceptions.ContextDepotApplicationException>(
                    () => store.WriteAtomicAsync(name, "changed", default));
            Assert.Equal("original", File.ReadAllText(path));
            return;
        }
        Assert.Empty(Directory.GetFiles(journal));
        Assert.Equal("original", (await store.GetAsync(outcome == "committed" ? b : a, default))?.Content);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Recovery_keeps_conflicting_files_and_marker_without_stopping_startup(bool sourceOccupied)
    {
        using var root = new TemporaryMarkdownRoot();
        var store = root.Store;
        const string a = "a/n.md", b = "b/n.md";
        await store.WriteAtomicAsync(b, "original", default);
        var hash = (await store.GetAsync(b, default))!.ContentHash;
        var source = Guid.NewGuid();
        var journal = Directory.CreateDirectory(store.ResolvePath(".document-moves"));
        await File.WriteAllTextAsync(Path.Combine(journal.FullName, $"{Guid.NewGuid():N}.{source:N}.{Guid.NewGuid():N}.pending"), System.Text.Json.JsonSerializer.Serialize(new { From = a, To = b, Hash = hash }));
        var other = sourceOccupied ? a : b;
        await store.WriteAtomicAsync(other, "other", default);
        var path = store.ResolvePath(other);
        await new MarkdownTransfer(store).RecoverAsync((_, _, _) =>
            Task.FromResult<(string, string, string, Guid)?>((a, b, hash, source)), default);
        Assert.Single(journal.GetFiles());
        Assert.Equal("other", File.ReadAllText(path));
        await store.WriteAtomicAsync("unrelated.md", "ok", default);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{invalid")]
    [InlineData("{\"From\":\"x.md\",\"To\":\"y.md\",\"Hash\":\"wrong\"}")]
    public async Task Invalid_manifest_reserves_trusted_paths_even_when_json_is_unusable(string json)
    {
        using var root = new TemporaryMarkdownRoot();
        var store = root.Store;
        const string from = "a/doc.md", to = "b/doc.md";
        await store.WriteAtomicAsync(to, "original", default);
        var original = store.ResolvePath(to);
        var hash = (await store.GetAsync(to, default))!.ContentHash;
        var source = Guid.NewGuid();
        var journal = Directory.CreateDirectory(store.ResolvePath(".document-moves"));
        var file = Path.Combine(journal.FullName, $"{Guid.NewGuid():N}.{source:N}.{Guid.NewGuid():N}.pending");
        await File.WriteAllTextAsync(file, json, default(CancellationToken));
        await new MarkdownTransfer(store).RecoverAsync((_, _, _) =>
            Task.FromResult<(string, string, string, Guid)?>((from, to, hash, source)), default);
        Assert.True(File.Exists(file));
        foreach (var path in new[] { from, to })
        {
            await Assert.ThrowsAsync<ContextDepotApplicationException>(() => store.WriteAtomicAsync(path, "later", default));
            await Assert.ThrowsAsync<ContextDepotApplicationException>(() => store.DeleteAsync(path, default));
        }
        Assert.Equal("original", File.ReadAllText(original));
        await store.WriteAtomicAsync("other.md", "allowed", default);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task Lost_reply_does_not_accept_changes_on_either_side(bool committed, bool replaceTarget)
    {
        using var root = new TemporaryMarkdownRoot();
        var store = root.Store;
        const string a = "a/doc.md", b = "b/doc.md";
        await store.WriteAtomicAsync(a, "original", default);
        var hash = (await store.GetAsync(a, default))!.ContentHash;
        var original = store.ResolvePath(a);
        var destination = store.ResolvePath(b);
        var journal = store.ResolvePath(".document-moves");
        var source = Guid.NewGuid();
        var target = Guid.NewGuid();
        var error = await Assert.ThrowsAsync<ContextDepotApplicationException>(() =>
            new MarkdownTransfer(store).MoveAsync(Guid.NewGuid(), source, target, a, b, hash,
                () => throw new Npgsql.NpgsqlException("lost"), default, () =>
                {
                    File.WriteAllText(replaceTarget ? destination : original, "external");
                    return Task.FromResult<Guid?>(committed ? target : source);
                }));
        Assert.Equal(ApplicationErrorCodes.KnowledgeMoveRecoveryPending, error.ErrorCode);
        Assert.Equal(replaceTarget ? "external" : "original", File.ReadAllText(destination));
        Assert.Equal(!replaceTarget, File.Exists(original));
        Assert.Single(Directory.GetFiles(journal));
        Assert.Equal(2, store.QuarantinedPaths.Length);
    }

    [Fact]
    public void Quarantined_rows_do_not_consume_repair_batch_slots()
    {
        using var root = new TemporaryMarkdownRoot();
        using var db = new ContextDepotDbContext(new DbContextOptionsBuilder<ContextDepotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused").Options, new WorkspaceAccessContext());
        var time = DateTimeOffset.UnixEpoch;
        var space = new Workspace(Guid.NewGuid(), null, "Space", "space", null, time, "space");
        var first = new Document(Guid.NewGuid(), space.Id, "a.md", "A", time);
        var next = new Document(Guid.NewGuid(), space.Id, "b.md", "B", time.AddMinutes(1));
        db.AttachRange(space, first, next);
        root.Store.Quarantine("space/a.md", "other/a.md");
        var blocked = root.Store.QuarantinedPaths;
        Assert.Same(next, PostgreSqlIndexRepairRepository.RepairQueue(new[] { first, next }.AsQueryable(), blocked, 1).Single());
        var sql = PostgreSqlIndexRepairRepository.RepairQueue(db.Documents, blocked, 1).ToQueryString();
        Assert.Contains("storage_path", sql);
        Assert.Contains("LIMIT", sql);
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
