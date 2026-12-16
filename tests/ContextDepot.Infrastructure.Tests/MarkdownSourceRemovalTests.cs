using ContextDepot.Application.Documents.Contracts;
using ContextDepot.Application.Documents.Dtos;
using ContextDepot.Infrastructure.Markdown;

namespace ContextDepot.Infrastructure.Tests;

public sealed class MarkdownSourceRemovalTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Restores_files_on_partial_delete_or_commit_failure(bool failSecondFile)
    {
        var store = new TestStore(failSecondFile);
        var committed = false;
        await Assert.ThrowsAsync<IOException>(() => MarkdownSourceRemoval.DeleteThenCommitAsync(store,
            ["a.md", "missing.md", "b.md"], () =>
            {
                committed = true;
                throw new IOException("Commit failed");
            }, CancellationToken.None));
        Assert.Equal(!failSecondFile, committed);
        Assert.Equal("A", store.Files["a.md"]);
        Assert.Equal("B", store.Files["b.md"]);
        Assert.False(store.Files.ContainsKey("missing.md"));
    }

    [Fact]
    public async Task Reports_both_errors_when_a_restore_also_fails()
    {
        var store = new TestStore(failSecondFile: true, failRestore: true);
        var error = await Assert.ThrowsAsync<AggregateException>(() => MarkdownSourceRemoval.DeleteThenCommitAsync(store,
            ["a.md", "b.md"], () => Task.CompletedTask, CancellationToken.None));
        Assert.Equal(2, error.InnerExceptions.Count);
    }

    private sealed class TestStore(bool failSecondFile, bool failRestore = false) : IMarkdownStore
    {
        public Dictionary<string, string> Files { get; } = new() { ["a.md"] = "A", ["b.md"] = "B" };
        public bool CanReadAndWrite() => true;
        public Task<MarkdownDocument?> GetAsync(string path, CancellationToken token) =>
            Task.FromResult(Files.TryGetValue(path, out var text) ? new MarkdownDocument(path, text, "") : null);
        public Task WriteAtomicAsync(string path, string content, CancellationToken token)
        {
            if (failRestore) throw new IOException("Restore failed");
            Files[path] = content;
            return Task.CompletedTask;
        }
        public Task DeleteAsync(string path, CancellationToken token)
        {
            if (failSecondFile && path == "b.md") throw new IOException("File in use");
            Files.Remove(path);
            return Task.CompletedTask;
        }
    }
}
