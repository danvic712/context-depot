using ContextDepot.Application.DataProtection;
using ContextDepot.Application.DataProtection.Enums;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Application.Telemetry.Contracts;
using ContextDepot.Application.Telemetry.Dtos;
using ContextDepot.Application.Telemetry.Enums;

namespace ContextDepot.Application.Telemetry;

/// <summary>Validates changes before persistence and never returns a credential.</summary>
/// <param name="repository">Persists revisioned settings.</param>
/// <param name="destination">Checks deployment-approved destinations.</param>
/// <param name="secrets">Protects replacement credentials before writing them.</param>
/// <param name="publisher">Serializes settings commits with runtime refresh.</param>
public sealed class TelemetrySettingsAppService(ITelemetrySettingsRepository repository, TelemetryDestinationPolicy destination,
    ISecretProtector secrets, ITelemetrySettingsPublisher publisher) : ITelemetrySettingsService
{
    /// <inheritdoc />
    public async Task<TelemetrySettings> GetAsync(CancellationToken cancellationToken) =>
        (await repository.GetAsync(cancellationToken)).ToDto();

    /// <inheritdoc />
    public async Task<TelemetrySettings> SaveAsync(SaveTelemetrySettingsRequest request, CancellationToken cancellationToken)
    {
        if (request.Revision < 0) throw Invalid("revision");
        if (request.Enabled && !request.TracesEnabled && !request.MetricsEnabled)
            throw Invalid("enabled");

        string? endpoint = null;
        if (request.Endpoint is not null)
        {
            if (!TelemetryDestinationPolicy.TryGetBaseAddress(request.Endpoint, out var uri) ||
                (request.Enabled && !destination.Allows(uri)))
                throw Invalid("endpoint");
            endpoint = uri.AbsoluteUri.TrimEnd('/');
        }
        if (request.Enabled && endpoint is null) throw Invalid("endpoint");

        if (request.CredentialAction == TelemetryCredentialAction.Replace)
        {
            if (endpoint is null || !TelemetryDestinationPolicy.IsValidCredential(request.Credential))
                throw Invalid("credential");
        }
        else if (request.Credential is not null || request.CredentialAction is not (TelemetryCredentialAction.Keep or TelemetryCredentialAction.Clear))
            throw Invalid("credentialAction");

        var saved = await publisher.SaveAndPublishTelemetryAsync(token => repository.SaveAsync(request.Revision, current =>
        {
            if (request.CredentialAction == TelemetryCredentialAction.Keep && current.ProtectedCredential is not null &&
                !string.Equals(endpoint, current.Endpoint, StringComparison.Ordinal))
                throw Invalid("credentialAction");

            var credential = request.CredentialAction switch
            {
                TelemetryCredentialAction.Replace => secrets.Protect(request.Credential!, SecretProtectionPurpose.TelemetryExportCredential),
                TelemetryCredentialAction.Clear => null,
                _ => current.ProtectedCredential
            };
            return new StoredTelemetrySettings(request.Enabled, endpoint, request.TracesEnabled, request.MetricsEnabled, current.Revision, credential);
        }, token), cancellationToken);
        return saved.ToDto();
    }

    private static ContextDepotApplicationException Invalid(string field) => new(ApplicationErrorCodes.InvalidRequest,
        new Dictionary<string, string[]> { [field] = [ApplicationErrorCodes.InvalidRequest] });
}
