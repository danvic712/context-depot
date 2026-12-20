namespace ContextDepot;

/// <summary>Separates public web files, MCP Skill packages, Workspace documents and private keys.</summary>
internal sealed class StoragePathGuard
{
    private readonly List<string> roots = [];

    internal StoragePathGuard(string webRoot)
    {
        roots.Add(Resolve(webRoot));
        Add("webroot", Path.Combine(AppContext.BaseDirectory, "skills"));
        Add("webroot", Path.Combine(AppContext.BaseDirectory, "locales"));
    }

    internal void Add(string key, string directory)
    {
        var resolved = Resolve(directory);
        EnsureSeparate(key, resolved);
        roots.Add(resolved);
    }

    internal void Check(string key, string file) => EnsureSeparate(key, Resolve(file));

    private void EnsureSeparate(string key, string path)
    {
        if (roots.Any(root => Contains(root, path) || Contains(path, root)))
            throw new InvalidOperationException(key);
    }

    private static bool Contains(string root, string path)
    {
        var comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        return path.Equals(root, comparison) ||
               path.StartsWith(Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar, comparison);
    }

    // An existing parent may be a link even when the final directory has yet to be created.
    private static string Resolve(string path, int depth = 0)
    {
        if (depth > 40) throw new IOException(nameof(StoragePathGuard));
        var current = Path.GetPathRoot(path)!;
        foreach (var segment in path[current.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            var target = new FileInfo(current).LinkTarget;
            if (target != null)
                current = Resolve(Path.GetFullPath(target, Path.GetDirectoryName(current)!), depth + 1);
        }
        return current;
    }
}
