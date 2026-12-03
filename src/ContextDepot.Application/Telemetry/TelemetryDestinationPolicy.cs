using System.Diagnostics.CodeAnalysis;

namespace ContextDepot.Application.Telemetry;

/// <summary>Validates telemetry endpoints and supported credential headers.</summary>
public sealed class TelemetryDestinationPolicy
{
    private static readonly HashSet<string> AuthenticationHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Authorization", "api-key", "x-api-key", "x-honeycomb-team", "dd-api-key", "x-sf-token"
    };

    /// <summary>Creates the policy with the configured authentication header.</summary>
    public TelemetryDestinationPolicy(string? credentialHeader = null)
    {
        var header = credentialHeader ?? "Authorization";
        CredentialHeader = AuthenticationHeaders.Contains(header) ? header : null;
    }

    /// <summary>The supported authentication header name, or null for an unsupported deployment setting.</summary>
    public string? CredentialHeader { get; }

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
