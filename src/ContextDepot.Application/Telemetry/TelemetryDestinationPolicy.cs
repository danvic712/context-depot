using System.Diagnostics.CodeAnalysis;

namespace ContextDepot.Application.Telemetry;

/// <summary>Operator-approved OTLP destinations. Enforce egress policy separately at deployment.</summary>
public sealed class TelemetryDestinationPolicy
{
    private readonly HashSet<string> origins;
    private static readonly HashSet<string> AuthenticationHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Authorization", "api-key", "x-api-key", "x-honeycomb-team", "dd-api-key", "x-sf-token"
    };

    /// <summary>Creates the policy from deployment-supplied HTTPS origins and authentication header.</summary>
    public TelemetryDestinationPolicy(IEnumerable<string> allowedOrigins, string? credentialHeader = null)
    {
        origins = allowedOrigins.Select(origin => TryGetBaseAddress(origin, out var uri) && uri.AbsolutePath == "/"
            ? uri.GetLeftPart(UriPartial.Authority) : null).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var header = credentialHeader ?? "Authorization";
        CredentialHeader = AuthenticationHeaders.Contains(header) ? header : null;
    }

    /// <summary>The approved authentication header name, or null for an unsupported deployment setting.</summary>
    public string? CredentialHeader { get; }

    /// <summary>Checks whether the address origin and configured credential header are approved.</summary>
    public bool Allows(Uri uri) => CredentialHeader is not null && origins.Contains(uri.GetLeftPart(UriPartial.Authority));

    /// <summary>Parses a supported HTTPS OTLP base address, with no signal suffix, query, fragment or user information.</summary>
    public static bool TryGetBaseAddress(string value, [NotNullWhen(true)] out Uri? uri)
    {
        uri = null;
        if (value.Length is 0 or > 1024 || !value.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            value.Any(c => c <= ' ' || c > '~' || c is '@' or '?' or '#' or '\\' or '%') ||
            !Uri.TryCreate(value, UriKind.Absolute, out var parsed) ||
            parsed.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6))
            return false;

        // Validate the raw path before Uri can normalize dot segments. Only literal path segments
        // are supported; encoded separators and path parameters have ambiguous proxy semantics.
        var pathStart = value.IndexOf('/', "https://".Length);
        var path = pathStart == -1 ? "" : value[pathStart..];
        var trimmedPath = path.TrimEnd('/');
        if (path.Contains("//", StringComparison.Ordinal) || !path.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '-' or '_' or '.' or '~') ||
            path.Split('/').Any(segment => segment is "." or "..") ||
            trimmedPath.EndsWith("/v1/traces", StringComparison.OrdinalIgnoreCase) ||
            trimmedPath.EndsWith("/v1/metrics", StringComparison.OrdinalIgnoreCase) ||
            trimmedPath.EndsWith("/v1/logs", StringComparison.OrdinalIgnoreCase))
            return false;

        uri = parsed;
        return true;
    }

    /// <summary>Checks that a credential is a bounded printable ASCII header value without surrounding spaces.</summary>
    public static bool IsValidCredential([NotNullWhen(true)] string? credential) => credential is { Length: > 0 and <= 4096 } &&
        credential[0] != ' ' && credential[^1] != ' ' && credential.All(c => c is >= ' ' and <= '~');
}
