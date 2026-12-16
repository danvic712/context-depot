using ContextDepot.Application.Documents.Contracts;
using ContextDepot.Application.Documents.Dtos;

namespace ContextDepot.Infrastructure.Markdown;

/// <summary>
/// Removes canonical Markdown files as one unit with the database commit that makes their removal permanent.
/// </summary>
internal static class MarkdownSourceRemoval
{
    /// <summary>
    /// Deletes every existing file, then runs the commit. If any step fails, the files already removed are restored.
    /// </summary>
    /// <param name="store">The canonical Markdown store.</param>
    /// <param name="paths">The relative paths to remove. Missing files are skipped.</param>
    /// <param name="commit">The database commit that finalizes the removal.</param>
    /// <param name="token">Cancels file removal before the commit starts.</param>
    /// <returns>A task that completes after the files are removed and the commit succeeds.</returns>
    /// <exception cref="AggregateException">
    /// A removal or the commit failed and at least one restored file could not be written back.
    /// </exception>
    internal static async Task DeleteThenCommitAsync(IMarkdownStore store, IEnumerable<string> paths,
        Func<Task> commit, CancellationToken token)
    {
        var originals = new List<MarkdownDocument>();
        try
        {
            foreach (var path in paths)
            {
                if (await store.GetAsync(path, token) is not { } original) continue;
                await store.DeleteAsync(path, token);
                originals.Add(original);
            }
            await commit();
        }
        catch (Exception failure)
        {
            var errors = new List<Exception> { failure };
            foreach (var original in originals)
            {
                try { await store.WriteAtomicAsync(original.Path, original.Content, CancellationToken.None); }
                catch (Exception restoreError) { errors.Add(restoreError); }
            }
            if (errors.Count > 1) throw new AggregateException(errors);
            throw;
        }
    }
}
