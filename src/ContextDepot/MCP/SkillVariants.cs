using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Extensions.Skills;
using Serilog;

namespace ContextDepot.MCP;

/// <summary>Builds isolated language variants from one approved package, preserving attachment bytes.</summary>
internal sealed class SkillVariants
{
#pragma warning disable MCPEXP005 // Keep experimental Skills types within the MCP adapter.
    private const int MaxFiles = 512;
    private const int MaxBytes = 16 * 1024 * 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    // Keep translated Markdown readable while retaining JSON quoting for YAML string values.
    private static readonly JsonSerializerOptions HeaderJson = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly Dictionary<string, McpServerSkillPackage> translations = new(StringComparer.OrdinalIgnoreCase);
    private readonly McpServerSkillPackage original;

    internal IEnumerable<McpServerSkillPackage> All => translations.Values.Append(original).Distinct();

    internal SkillVariants(McpServerSkillPackage package, McpServerSkillFile[] files, string locales, string name, bool bundled)
    {
        original = package;
        if (bundled)
        {
            translations.Add("en", package);
            translations.Add("en-US", package);
        }
        try
        {
            if (!Directory.Exists(locales) || IsLink(locales)) return;
            var entry = files.Single(f => f.Path == "SKILL.md");
            var hash = "sha256:" + Convert.ToHexStringLower(SHA256.HashData(entry.Content.Span));
            foreach (var directory in Directory.EnumerateDirectories(locales).Order(StringComparer.Ordinal))
            {
                var tag = Path.GetFileName(directory);
                if (!SkillLanguagePreferences.IsValid(tag) || translations.ContainsKey(tag)) continue;
                try
                {
                    var folder = Path.Combine(directory, "skills");
                    var path = Path.Combine(folder, name + ".md");
                    if (IsLink(directory) || !Directory.Exists(folder) || IsLink(folder) || !File.Exists(path) || IsLink(path))
                        continue;
                    var text = StrictUtf8.GetString(SkillFileReader.ReadBounded(path, MaxBytes)).TrimStart('\uFEFF');
                    translations.Add(tag, Translate(text, hash, name, tag, files));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
                    or ArgumentException or InvalidOperationException or NotSupportedException or JsonException)
                {
                    Log.Warning("Skipping invalid or stale translation for {SkillName} ({Language})", name, tag);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning("Cannot enumerate translations for {SkillName}", name);
        }
    }

    private static bool IsLink(string path) => File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);

    /// <summary>Captures the original and all visible files once. Never follow links into another package.</summary>
    internal static McpServerSkillFile[] Snapshot(string path)
    {
        var files = new List<McpServerSkillFile>();
        var remaining = MaxBytes;
        Visit(path);
        return files.OrderBy(f => f.Path, StringComparer.Ordinal).ToArray();

        void Visit(string directory)
        {
            foreach (var file in Directory.EnumerateFileSystemEntries(directory))
            {
                var attributes = File.GetAttributes(file);
                if (attributes.HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
                if ((attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 ||
                    Path.GetFileName(file).StartsWith('.')) continue;
                if (attributes.HasFlag(FileAttributes.Directory))
                {
                    Visit(file);
                    continue;
                }
                if (files.Count >= MaxFiles) throw new InvalidDataException();
                var bytes = SkillFileReader.ReadBounded(file, remaining);
                remaining -= bytes.Length;
                files.Add(new McpServerSkillFile
                {
                    Path = Path.GetRelativePath(path, file).Replace(Path.DirectorySeparatorChar, '/'),
                    Content = bytes
                });
            }
        }
    }

    private McpServerSkillPackage Translate(string text, string hash, string name, string tag, McpServerSkillFile[] files)
    {
        text = text.ReplaceLineEndings("\n");
        var end = text.IndexOf("\n---\n", StringComparison.Ordinal);
        if (!text.StartsWith("---\n", StringComparison.Ordinal) || end < 4 || string.IsNullOrWhiteSpace(text[(end + 5)..]))
            throw new InvalidDataException();

        // Parse the overlay with the same YAML rules as a published Skill.
        var parsed = McpServerSkillPackage.Create([McpServerSkillFile.FromText("SKILL.md", $"---\nname: {name}\n{text[4..]}")]);
        var overlay = parsed.Skill.ProtocolSkill!.Frontmatter;
        if (overlay.Count != 3 || overlay["sourceHash"]?.GetValue<string>() != hash ||
            overlay["description"]?.GetValue<string>() is not { } description || string.IsNullOrWhiteSpace(description))
            throw new InvalidDataException();

        var metadata = original.Skill.ProtocolSkill!.Frontmatter.DeepClone().AsObject();
        metadata["description"] = description;
        var header = string.Join("\n", metadata.Select(field => JsonSerializer.Serialize(field.Key, HeaderJson) + ": " + (field.Value?.ToJsonString(HeaderJson) ?? "null")));
        var markdown = $"---\n{header}\n---\n{text[(end + 5)..]}";
        if (StrictUtf8.GetByteCount(markdown) + files.Where(f => f.Path != "SKILL.md").Sum(f => f.Content.Length) > MaxBytes)
            throw new InvalidDataException();
        var translated = McpServerSkillPackage.Create(files.Select(file => file.Path == "SKILL.md"
            ? McpServerSkillFile.FromText("SKILL.md", markdown) : file),
            new McpServerSkillPackageCreateOptions { Uri = $"skill://locales/{tag}/{name}/SKILL.md" });
        if (!JsonNode.DeepEquals(metadata, translated.Skill.ProtocolSkill!.Frontmatter))
            throw new InvalidDataException();
        return translated;
    }

    /// <summary>Apply exclusions to the actual package, since aliases can share one URI.</summary>
    internal McpServerSkillPackage Select(SkillLanguagePreferences languages)
    {
        foreach (var language in languages.Candidates)
        {
            if (translations.TryGetValue(language, out var match) &&
                !languages.Excluded.Any(tag => translations.GetValueOrDefault(tag) == match))
                return match;
        }
        return original;
    }
#pragma warning restore MCPEXP005
}
