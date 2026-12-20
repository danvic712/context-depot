using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Infrastructure.Options;

namespace ContextDepot;

/// <summary>Resolves persistent paths once, before creating the file logger or registering services.</summary>
internal sealed class StorageOptions
{
    private const string RootKey = "ContextDepot:DataRoot";
    private const string MarkdownKey = "ContextDepot:MarkdownRoot";
    private const string RingKey = "DataProtection:KeyRingPath";

    public string? DataRoot { get; set; }
    public string? MarkdownRoot { get; set; }
    internal string KeyRingPath { get; private set; } = string.Empty;
    public string? SkillsRoot => DataRoot is null ? null : Path.Combine(DataRoot, "skills");

    /// <summary>Resolves overrides against the Host content root and validates the complete layout before any writes.</summary>
    internal static StorageOptions Apply(IConfiguration configuration, string contentRoot, bool production,
        string? webRoot = null)
    {
        var options = configuration.GetSection("ContextDepot").Get<StorageOptions>() ?? new();
        if (options.DataRoot is { } root)
        {
            if (string.IsNullOrWhiteSpace(root) || (production && !Path.IsPathFullyQualified(root)))
                throw new InvalidOperationException(RootKey);
            options.DataRoot = Path.GetFullPath(root, contentRoot);
            options.MarkdownRoot ??= Path.Combine(options.DataRoot, "knowledge");
            configuration[MarkdownKey] = options.MarkdownRoot;
            configuration[RingKey] ??= Path.Combine(options.DataRoot, "keys");
        }

        var guard = new StoragePathGuard(webRoot ?? Path.Combine(contentRoot, "wwwroot"));
        if (options.SkillsRoot is { } skills)
        {
            guard.Add(RootKey, skills);
            guard.Add(RootKey, Path.Combine(options.DataRoot!, "locales"));
        }
        options.MarkdownRoot ??= new MarkdownStoreOptions().Root;
        if (string.IsNullOrWhiteSpace(options.MarkdownRoot)) throw new InvalidOperationException(MarkdownKey);
        options.MarkdownRoot = Path.GetFullPath(options.MarkdownRoot, contentRoot);
        guard.Add(MarkdownKey, options.MarkdownRoot);
        options.KeyRingPath = ResolveKeyRing(configuration[RingKey], contentRoot, production);
        guard.Add(RingKey, options.KeyRingPath);

        foreach (var sink in FileSinks(configuration))
        {
            var path = sink.Value ?? Path.Combine(options.DataRoot ?? contentRoot, "logs", "context-depot-.log");
            if (string.IsNullOrWhiteSpace(path) || Path.EndsInDirectorySeparator(path))
                throw new InvalidOperationException(sink.Path);
            var absolute = Path.GetFullPath(path, contentRoot);
            if (Directory.Exists(absolute)) throw new InvalidOperationException(sink.Path);
            guard.Check(sink.Path, absolute);
            sink.Value = absolute;
        }
        return options;
    }

    private static string ResolveKeyRing(string? path, string contentRoot, bool production)
    {
        if (!production && string.IsNullOrWhiteSpace(path))
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrWhiteSpace(local))
                path = Path.Combine(local, "ContextDepot", "DataProtectionKeys");
        }
        if (string.IsNullOrWhiteSpace(path) || (production && !Path.IsPathFullyQualified(path)))
            throw new InvalidOperationException(ApplicationErrorCodes.DataProtectionKeyRingInvalid);
        return Path.GetFullPath(path, contentRoot);
    }

    private static IEnumerable<IConfigurationSection> FileSinks(IConfiguration configuration) =>
        configuration.GetSection("Serilog:WriteTo").GetChildren()
            .Where(sink => string.Equals(sink["Name"], "File", StringComparison.OrdinalIgnoreCase))
            .Select(sink => sink.GetSection("Args:path"));

    /// <summary>Probes writable storage without writing to the read-only Skill mount.</summary>
    internal void Prepare(IConfiguration configuration)
    {
        CheckWritable(MarkdownKey, MarkdownRoot!);
        CheckWritable(RingKey, KeyRingPath);
        foreach (var sink in FileSinks(configuration))
            CheckWritable(sink.Path, Path.GetDirectoryName(sink.Value!)!);
        if (SkillsRoot is not { } skills) return;
        try
        {
            Directory.CreateDirectory(skills);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException(RootKey, ex);
        }

        static void CheckWritable(string key, string path)
        {
            try
            {
                var directory = Directory.CreateDirectory(path);
                using var probe = new FileStream(Path.Combine(directory.FullName, Path.GetRandomFileName()),
                    FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new InvalidOperationException(key, ex);
            }
        }
    }
}
