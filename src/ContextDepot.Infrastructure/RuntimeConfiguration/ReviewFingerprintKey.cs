using System.Security.Cryptography;
using System.Text.Json;
using ContextDepot.Domain.Settings;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace ContextDepot.Infrastructure.RuntimeConfiguration;

/// <summary>Protects per-installation review fingerprints separately from conversation content.</summary>
public sealed class ReviewFingerprintKey(IDataProtectionProvider provider)
{
    private readonly IDataProtector protector = provider.CreateProtector("ContextDepot.KnowledgeReview.FingerprintKey.v1");

    internal string CreateProtectedKey() =>
        JsonSerializer.Serialize(protector.Protect(Convert.ToHexString(RandomNumberGenerator.GetBytes(32))));

    internal static IQueryable<ApplicationSetting> Uninitialized(ContextDepotDbContext db) =>
        db.ApplicationSettings.Where(row => row.Key == ReviewEvidenceSettings.SecretKey && row.ValueJson == "\"\"");

    /// <summary>Fill only the migration's empty placeholder. Never overwrite existing ciphertext.</summary>
    internal async Task InitializeAsync(ContextDepotDbContext db, CancellationToken ct)
    {
        var pending = Uninitialized(db);
        if (!await pending.AnyAsync(ct)) return;
        var secret = CreateProtectedKey();
        await pending.ExecuteUpdateAsync(update => update.SetProperty(row => row.ValueJson, secret)
            .SetProperty(row => row.UpdatedAt, DateTimeOffset.UtcNow), ct);
    }

    internal async Task<string?> ReadAsync(ContextDepotDbContext db, CancellationToken ct)
    {
        var encrypted = await db.ApplicationSettings.AsNoTracking().Where(row => row.Key == ReviewEvidenceSettings.SecretKey)
            .Select(row => row.ValueJson).SingleOrDefaultAsync(ct);
        return ReadKey(encrypted);
    }

    internal string? ReadKey(string? value)
    {
        if (value is null) return null;
        try
        {
            var encrypted = JsonSerializer.Deserialize<string>(value);
            if (string.IsNullOrWhiteSpace(encrypted)) return null;
            var key = protector.Unprotect(encrypted);
            return key.Trim().Length >= 32 ? key : null;
        }
        catch (Exception ex) when (ex is JsonException or CryptographicException or FormatException)
        {
            return null;
        }
    }
}
