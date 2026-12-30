using System.Security.Cryptography;
using System.Text;
using ContextDepot.Application.AgentSessions.Dtos;

namespace ContextDepot.Infrastructure.AgentSessions;

/// <summary>Authenticate one immutable automatic pair independently of model-supplied tool arguments.</summary>
internal sealed record CaptureHostProof(string Project, string Revision, string? Parent, long IssuedAt, string Branch)
{
    internal string Node => Digest(Branch + "." + Revision);
    internal string? ParentNode => Parent is null ? null : Digest(Branch + "." + Parent);

    internal const string Header = "X-ContextDepot-Continuity";

    internal static string Digest(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    internal static CaptureHostProof? Verify(string? header, IReadOnlyDictionary<string, CaptureHostRegistration> hosts,
        AuthorizedCaptureEnvelope envelope, DateTimeOffset now)
    {
        if (header is not { Length: > 0 and <= 384 } || envelope.SourceEventId is null ||
            envelope.Messages is not [{ Phase: "user" } user, { Phase: "assistant" } assistant] ||
            user.Agent is not ("pi" or "thinkrail") ||
            header.Split('.') is not ["v1", var host, var stamp, var project, var branch, var parent, var signature] ||
            !Guid.TryParseExact(host, "N", out _) || !long.TryParse(stamp, out var seconds) ||
            seconds < now.ToUnixTimeSeconds() - 30 || seconds > now.ToUnixTimeSeconds() + 5 ||
            !Hex(project) || !Hex(branch) || parent != "-" && !Hex(parent) || !Hex(signature)) return null;
        if (host.Length != 32 || host.Any(char.IsUpper) ||
            !hosts.TryGetValue(host, out var registration) || registration is null ||
            !Guid.TryParse(registration.KeyId, out var keyId) || keyId == Guid.Empty || keyId != user.AccessKeyId ||
            registration.Secret is not { Length: 64 } secret || !secret.All(char.IsAsciiHexDigit)) return null;
        var revision = Digest(string.Join(".", "v1", host, project, branch, parent, user.Agent,
            Digest(user.ClientSessionId), Digest(user.TurnId), Digest(envelope.SourceEventId), user.ContentHash, assistant.ContentHash));
        var expected = HMACSHA256.HashData(Convert.FromHexString(secret), Encoding.ASCII.GetBytes(stamp + "." + revision));
        return CryptographicOperations.FixedTimeEquals(expected, Convert.FromHexString(signature))
            ? new(Digest(host + "." + project), revision, parent == "-" ? null : parent, seconds, branch) : null;
    }

    private static bool Hex(string value) => value.Length == 64 && value.All(char.IsAsciiHexDigit);
}
