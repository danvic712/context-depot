using ContextDepot.Domain.Settings;
using Microsoft.Extensions.Logging;

namespace ContextDepot.Infrastructure.RuntimeConfiguration;

/// <summary>Publishes the review authorization and its protected database key as a single runtime decision.</summary>
public sealed class ReviewEvidenceSettings(ReviewFingerprintKey keys, ILogger<ReviewEvidenceSettings> logger)
{
    internal const string EnabledKey = "KnowledgeReview:AllowCaptureEvidence";
    internal const string SecretKey = "KnowledgeReview:FingerprintKey";
    internal ReviewFingerprintKey Keys => keys;
    private string? currentKey;
    internal string? FingerprintKey => Volatile.Read(ref currentKey);

    internal static bool Owns(string key) => key is EnabledKey or SecretKey;

    internal void Authorize(string? key) => Volatile.Write(ref currentKey, key);

    /// <summary>Fail closed on missing or unreadable settings without exposing secrets through IConfiguration.</summary>
    internal void Publish(IEnumerable<ApplicationSetting> records)
    {
        var enabled = records.SingleOrDefault(x => x.Key == EnabledKey)?.ValueJson == "true";
        var key = enabled ? keys.ReadKey(records.SingleOrDefault(x => x.Key == SecretKey)?.ValueJson) : null;
        Authorize(key);
        if (enabled && key is null)
            logger.LogWarning("Review evidence is unavailable. Check the protected fingerprint key and Data Protection key ring.");
    }
}
