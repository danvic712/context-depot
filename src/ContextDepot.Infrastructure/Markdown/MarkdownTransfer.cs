using System.Text.Json;
using ContextDepot.Application.Shared.Exceptions;
using Microsoft.Extensions.Logging;

namespace ContextDepot.Infrastructure.Markdown;

/// <summary>Keep the canonical paths reserved until ownership and the file revision agree.</summary>
internal sealed class MarkdownTransfer(FileSystemMarkdownStore store, ILogger? logger = null)
{
    private sealed record Manifest(string From, string To, string Hash);
    private readonly string journal = store.ResolvePath(".document-moves");
    private static ContextDepotApplicationException Conflict() => new(ApplicationErrorCodes.KnowledgeMoveConflict);

    internal async Task MoveAsync(Guid id, Guid sourceId, Guid targetId, string from, string to,
        string hash, Func<Task> commit, CancellationToken ct, Func<Task<Guid?>>? owner = null)
    {
        var source = store.ResolvePath(from);
        var target = store.ResolvePath(to);
        ct.ThrowIfCancellationRequested();
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        Directory.CreateDirectory(journal);
        if (File.Exists(target) || Directory.Exists(target))
            throw new ContextDepotApplicationException(ApplicationErrorCodes.KnowledgeMoveDestinationOccupied);
        if ((await store.GetAsync(from, ct))?.ContentHash != hash)
            throw new ContextDepotApplicationException(ApplicationErrorCodes.KnowledgeMoveSourceChanged);
        var marker = Path.Combine(journal, $"{id:N}.{sourceId:N}.{targetId:N}.pending");
        var temp = marker + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await JsonSerializer.SerializeAsync(stream, new Manifest(from, to, hash), cancellationToken: ct);
                stream.Flush(true);
            }
            File.Move(temp, marker);
        }
        finally { File.Delete(temp); }
        try { File.Move(source, target, overwrite: false); }
        catch
        {
            File.Delete(marker);
            if (File.Exists(target) || Directory.Exists(target))
                throw new ContextDepotApplicationException(ApplicationErrorCodes.KnowledgeMoveDestinationOccupied);
            if (!File.Exists(source)) throw new ContextDepotApplicationException(ApplicationErrorCodes.KnowledgeMoveSourceChanged);
            throw;
        }

        Exception? rejected = null;
        Guid? current = targetId;
        try
        {
            await VerifyAsync(to, from, hash);
            try
            {
                await commit();
            }
            catch (Exception failure)
            {
                rejected = failure;
                // A lost COMMIT reply cannot tell us which side owns the bytes.
                if (failure is Npgsql.PostgresException) current = sourceId;
                else if (owner != null) current = await owner();
                else current = failure is Npgsql.NpgsqlException or TimeoutException ? null : sourceId;
            }

            // An external editor may have replaced either file while the database was settling.
            if (current != targetId && current != sourceId) throw Conflict();
            await VerifyAsync(to, from, hash);
            if (current == sourceId)
            {
                File.Move(target, source, overwrite: false);
                await VerifyAsync(from, to, hash);
            }
            File.Delete(marker);
        }
        catch (Exception error)
        {
            store.Quarantine(from, to);
            logger?.LogError(error, "Unresolved document transfer {DocumentId}", id);
            throw new ContextDepotApplicationException(ApplicationErrorCodes.KnowledgeMoveRecoveryPending);
        }
        if (current == sourceId && rejected != null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(rejected).Throw();
    }

    private async Task VerifyAsync(string present, string absent, string hash)
    {
        var other = store.ResolvePath(absent);
        if (File.Exists(other) || Directory.Exists(other) ||
            (await store.GetAsync(present, CancellationToken.None))?.ContentHash != hash) throw Conflict();
    }

    /// <summary>Reconcile each journal independently. Only move files between paths verified against database metadata.</summary>
    internal async Task RecoverAsync(Func<Guid, Guid, Guid, Task<(string From, string To, string Hash, Guid Owner)?>> resolve,
        CancellationToken ct)
    {
        if (!Directory.Exists(journal)) return;
        foreach (var marker in Directory.EnumerateFiles(journal, "*.pending"))
        {
            ct.ThrowIfCancellationRequested();
            if (Path.GetFileName(marker).Split('.') is not [var id, var source, var target, "pending"] ||
                !Guid.TryParseExact(id, "N", out var doc) || !Guid.TryParseExact(source, "N", out var from) ||
                !Guid.TryParseExact(target, "N", out var to)) continue;
            Manifest? snapshot = null;
            Manifest? expected = null;
            try
            {
                // Resolve trusted paths even when the journal cannot be read or parsed.
                try
                {
                    snapshot = JsonSerializer.Deserialize<Manifest>(await File.ReadAllBytesAsync(marker, ct));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                {
                    logger?.LogWarning(ex, "Unreadable transfer manifest for {DocumentId}", doc);
                }
                var paths = await resolve(doc, from, to) ?? throw Conflict();
                expected = new Manifest(paths.From, paths.To, paths.Hash);
                if (snapshot != expected || (paths.Owner != from && paths.Owner != to)) throw Conflict();
                var owned = paths.Owner == from ? paths.From : paths.To;
                var other = paths.Owner == from ? paths.To : paths.From;
                var existing = await store.GetAsync(owned, ct);
                if (existing == null)
                {
                    if ((await store.GetAsync(other, ct))?.ContentHash != paths.Hash) throw Conflict();
                    File.Move(store.ResolvePath(other), store.ResolvePath(owned), overwrite: false);
                }
                await VerifyAsync(owned, other, paths.Hash);
                File.Delete(marker);
            }
            catch (Exception error) when (!ct.IsCancellationRequested)
            {
                if (expected != null) store.Quarantine(expected.From, expected.To);
                if (snapshot != null) store.Quarantine(snapshot.From, snapshot.To);
                logger?.LogError(error, "Document transfer {DocumentId} requires manual reconciliation", doc);
            }
        }
    }
}
