using System.Security.Cryptography;
using System.Text.Json;
using ContextDepot.Infrastructure.Exceptions;
using ContextDepot.Application.Shared.Exceptions;

namespace ContextDepot.Infrastructure.Markdown;

/// <summary>Moves reviewed files into same-volume staging until PostgreSQL determines their fate.</summary>
internal sealed class WorkspaceFileRemoval(FileSystemMarkdownStore store)
{
    internal sealed record Source(string Path, string? Hash);
    private sealed record Manifest(Guid WorkspaceId, Source[] Sources);
    private readonly string pending = store.ResolvePath(".workspace-deletions");

    internal async Task<Source> InspectAsync(string path, CancellationToken token) =>
        new(path, await HashAsync(store.ResolvePath(path), token));

    private static async Task<string?> HashAsync(string path, CancellationToken token)
    {
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            return Convert.ToHexString(await SHA256.HashDataAsync(stream, token));
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    /// <summary>Publishes a durable manifest before the first move. Checks the bytes actually moved.</summary>
    internal async Task<string> StageAsync(Guid workspaceId, Source[] sources, CancellationToken token)
    {
        var directory = Path.Combine(pending, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, "manifest.tmp");
        await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            await JsonSerializer.SerializeAsync(stream, new Manifest(workspaceId, sources), cancellationToken: token);
            stream.Flush(true);
        }
        File.Move(temporary, Path.Combine(directory, "manifest.json"));
        try
        {
            for (var index = 0; index < sources.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                var source = sources[index];
                var path = store.ResolvePath(source.Path);
                var staged = Path.Combine(directory, $"{index}.md");
                if (source.Hash is not null)
                {
                    try { File.Move(path, staged); }
                    catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
                    {
                        throw new ContextDepotApplicationException(ApplicationErrorCodes.WorkspaceConcurrencyConflict);
                    }
                }
                if (await HashAsync(source.Hash is null ? path : staged, token) != source.Hash)
                    throw new ContextDepotApplicationException(ApplicationErrorCodes.WorkspaceConcurrencyConflict);
            }
            return directory;
        }
        catch
        {
            Finish(directory, sources, restore: true);
            throw;
        }
    }

    /// <summary>Replays incomplete moves, including a crash between commit and cleanup.</summary>
    internal async Task RecoverAsync(Func<Guid, Task<bool>> workspaceExists, CancellationToken token)
    {
        if (!Directory.Exists(pending)) return;
        foreach (var directory in Directory.EnumerateDirectories(pending))
        {
            token.ThrowIfCancellationRequested();
            if (!Guid.TryParseExact(Path.GetFileName(directory), "N", out _)) continue;
            var path = Path.Combine(directory, "manifest.json");
            if (!File.Exists(path)) continue;
            var manifest = JsonSerializer.Deserialize<Manifest>(await File.ReadAllBytesAsync(path, token))
                ?? throw new InvalidDataException(InfrastructureErrorCodes.InvalidWorkspaceDeletionManifest);
            Finish(directory, manifest.Sources, await workspaceExists(manifest.WorkspaceId));
        }
    }

    internal void Finish(string directory, Source[] sources, bool restore)
    {
        for (var index = 0; index < sources.Length; index++)
        {
            var staged = Path.Combine(directory, $"{index}.md");
            if (!File.Exists(staged)) continue;
            if (restore)
            {
                var path = store.ResolvePath(sources[index].Path);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.Move(staged, path, overwrite: false);
            }
            else File.Delete(staged);
        }
        File.Delete(Path.Combine(directory, "manifest.json"));
        Directory.Delete(directory);
    }
}
