using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Extensions.Skills;
using Serilog;

namespace ContextDepot.MCP;

/// <summary>Builds an immutable catalog from the application bundle and explicitly published user directories.</summary>
internal static class SkillCatalog
{
#pragma warning disable MCPEXP005 // SEP-2640 is exposed by the SDK's experimental package API.
    private const int PageSize = 32;

    /// <summary>Only approved, valid packages contribute to discovery, direct reads or capability declarations.</summary>
    internal static IReadOnlyList<SkillVariants> Register(IMcpServerBuilder builder, string? skillsRoot,
        string[] publishedNames)
    {
        const string builtIn = "context-depot";
        var packages = new List<SkillVariants>();
        var publishedUris = new HashSet<string>(StringComparer.Ordinal);
        Load(Path.Combine(AppContext.BaseDirectory, "skills"), builtIn, true);
        if (skillsRoot is not null)
        {
            foreach (var group in publishedNames.GroupBy(name => name, StringComparer.OrdinalIgnoreCase))
            {
                var name = group.Key;
                if (group.Count() != 1 || name is builtIn or "locales" || string.IsNullOrEmpty(name) ||
                    name.Length > 64 || name.Any(c => !char.IsAsciiLetterLower(c) && !char.IsAsciiDigit(c) && c != '-'))
                {
                    Log.Warning("Skipping invalid or duplicate Skill publication entry");
                    continue;
                }
                Load(skillsRoot, name, false);
            }
        }
        if (packages.Count == 0) return packages;

        // Register every immutable URI, but expose just one variant per name in skills/list.
        builder.WithSkillPackages(packages.SelectMany(skill => skill.All)).WithSkills(options =>
            options.ListSkillsFilters.Add(_ => (context, _) =>
            {
                var http = (context.Services ?? context.Server.Services)?.GetService<IHttpContextAccessor>()?.HttpContext;
                var languages = SkillLanguagePreferences.Parse(http?.Request);
                var selected = packages.Select(skill => skill.Select(languages))
                    .OrderBy(p => p.Skill.Id, StringComparer.Ordinal).ToArray();
                return ValueTask.FromResult(Page(selected, context.Params?.Cursor, languages));
            }));

        return packages;

        void Load(string root, string name, bool bundled)
        {
            try
            {
                var path = Path.Combine(root, name);
                if (File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint) ||
                    File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint) ||
                    (bundled && !Directory.EnumerateFileSystemEntries(path).Select(Path.GetFileName).SequenceEqual(["SKILL.md"])))
                    throw new InvalidDataException();
                var files = SkillVariants.Snapshot(path);
                var package = McpServerSkillPackage.Create(files);
                if (package.Skill.Id != $"skill://{name}/SKILL.md")
                    throw new InvalidDataException();
                var locales = Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(root))!, "locales");
                var variants = new SkillVariants(package, files, locales, name, bundled);
                var uris = new HashSet<string>(StringComparer.Ordinal);
                foreach (var resource in variants.All.SelectMany(v => v.Skill.ProtocolSkill!.Resources.Entries!))
                {
                    if (!uris.Add(resource.Uri) || publishedUris.Contains(resource.Uri))
                        throw new InvalidDataException();
                }
                publishedUris.UnionWith(uris);
                packages.Add(variants);
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or InvalidDataException or UnauthorizedAccessException or NotSupportedException or JsonException)
            {
                Log.Warning("Skipping unavailable Skill {SkillName} ({Reason})", name, ex.GetType().Name);
            }
        }
    }

    /// <summary>Verifies the published bundle using the runtime loader without starting the application.</summary>
    internal static bool VerifyBundle()
    {
        var services = new ServiceCollection();
        var packages = Register(services.AddMcpServer(), null, []);
        if (packages.Count != 1) return false;
        var request = new DefaultHttpContext().Request;
        request.Headers.AcceptLanguage = "zh-CN";
        return packages[0].Select(SkillLanguagePreferences.Parse(request)).Skill.Id == "skill://locales/zh-CN/context-depot/SKILL.md";
    }

    private static ListSkillsResult Page(McpServerSkillPackage[] packages, string? cursor, SkillLanguagePreferences languages)
    {
        var languageKey = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(languages.CursorKey)));
        string Cursor(string id) => languageKey + ":" + id;
        var start = 0;
        if (cursor != null)
        {
            start = Array.FindIndex(packages, p => Cursor(p.Skill.Id) == cursor);
            if (start <= 0 || start % PageSize != 0)
                throw new McpProtocolException(nameof(cursor), McpErrorCode.InvalidParams);
        }
        var end = Math.Min(start + PageSize, packages.Length);
        return new ListSkillsResult
        {
            Skills = packages[start..end].Select(p => p.Skill.ProtocolSkill!).ToList(),
            NextCursor = end < packages.Length ? Cursor(packages[end].Skill.Id) : null
        };
    }
#pragma warning restore MCPEXP005
}
