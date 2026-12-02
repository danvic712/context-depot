using System.Net;
using ContextDepot.Application.DataProtection;
using ContextDepot.Application.DataProtection.Enums;
using ContextDepot.Application.Telemetry;
using ContextDepot.Infrastructure.Telemetry;
using OpenTelemetry;
using OpenTelemetry.Exporter;

namespace ContextDepot.Telemetry;

/// <summary>Fences the official exporter's HTTP client without handling the OTLP wire format.</summary>
internal sealed class OtlpTransport : IDisposable
{
    internal const string HttpClientName = "ContextDepot.Otlp";
    private const string SdkRetryVariable = "OTEL_DOTNET_EXPERIMENTAL_OTLP_RETRY";
    private static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(3);
    private readonly TelemetryRuntimeState runtime;
    private readonly TelemetryDestinationPolicy destination;
    private readonly ISecretProtector secrets;
    private readonly TimeProvider clock;
    private readonly HttpClient client;
    private readonly ILogger<OtlpTransport> logger;
    private readonly AsyncLocal<ExportOperation?> current = new();
    private int reportedUnverifiedResponses;
    // At most one export per signal; only touched under the publication gate.
    private readonly HashSet<ExportOperation> active = [];

    public OtlpTransport(TelemetryRuntimeState runtime, TelemetryDestinationPolicy destination, ISecretProtector secrets,
        TimeProvider clock, IHttpClientFactory clients, ILogger<OtlpTransport> logger)
    {
        this.runtime = runtime;
        this.destination = destination;
        this.secrets = secrets;
        this.clock = clock;
        this.logger = logger;
        client = clients.CreateClient(HttpClientName);
        runtime.Changed += CancelObsolete;
    }

    // The standalone SDK constructors honor this SDK-wide setting, which has no public override.
    // Never construct a standalone exporter when it could persist or retry an unfenced payload.
    public bool CanCreateExporter { get; } = !Environment.GetEnvironmentVariables().Keys.OfType<string>()
        .Any(name => name.Equals(SdkRetryVariable, StringComparison.OrdinalIgnoreCase) &&
                     !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name)));

    public void ReportUnsupportedSettings() => logger.LogWarning(
        "OTLP export requires OTEL_DOTNET_EXPERIMENTAL_OTLP_RETRY to be unset; ContextDepot owns retries and does not spool telemetry");

    public OtlpExporterOptions Options(bool metrics) => new()
    {
        Protocol = OtlpExportProtocol.HttpProtobuf,
        // This address never reaches the network. The bridge builds the actual URI under the runtime gate.
        Endpoint = new Uri("https://contextdepot.invalid/v1/" + (metrics ? "metrics" : "traces")),
        Headers = "",
        Compression = OtlpExportCompression.None,
        TimeoutMilliseconds = 20000,
        MaxRequestSizeBytes = 4 * 1024 * 1024,
        HttpClientFactory = () => new HttpClient(new Bridge(this, metrics)) { Timeout = TimeSpan.FromSeconds(20) }
    };

    public bool Export(ExportFence fence, Func<bool> export, CancellationToken stoppingToken)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        var attempt = new ExportOperation(fence, cancellation);
        if (!runtime.WithCurrent(value => fence.Matches(value) && active.Add(attempt))) return true;
        current.Value = attempt;
        try
        {
            using var suppression = SuppressInstrumentationScope.Begin();
            var succeeded = export();
            if (attempt.ResponseUnverified)
            {
                var bit = fence.Metrics ? 2 : 1;
                if ((Interlocked.Or(ref reportedUnverifiedResponses, bit) & bit) == 0)
                    logger.LogInformation("OTLP {Signal} receiver returned a success response with an unverified body; partial rejection counts are unavailable",
                        fence.Metrics ? "metrics" : "traces");
            }
            return succeeded;
        }
        catch (Exception)
        {
            // The SDK/HTTP exception can include endpoint or server content; log no raw diagnostics here.
            return false;
        }
        finally
        {
            current.Value = null;
            runtime.WithCurrent(_ => active.Remove(attempt));
        }
    }

    private void CancelObsolete(TelemetryGeneration next)
    {
        foreach (var attempt in active)
            if (!attempt.Fence.Matches(next)) _ = attempt.Cancellation.CancelAsync();
    }

    private async Task<HttpResponseMessage> SendAsync(HttpContent? content, bool metrics, CancellationToken cancellationToken)
    {
        var attempt = current.Value;
        if (content is null || attempt is null || attempt.Fence.Metrics != metrics || attempt.Started)
            return new(HttpStatusCode.BadRequest);
        attempt.Started = true;
        using var export = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, attempt.Cancellation.Token);
        try
        {
            for (var index = 0; index < 3; index++)
            {
                var (outcome, delay) = await SendOnceAsync(attempt.Fence, content, export.Token);
                if (outcome is Outcome.Accepted or Outcome.Unverified)
                {
                    attempt.ResponseUnverified = outcome == Outcome.Unverified;
                    return new(HttpStatusCode.OK);
                }
                if (outcome != Outcome.Retry || index == 2 || delay > MaxDelay) break;
                await Task.Delay(delay ?? TimeSpan.FromMilliseconds(250 * (1 << index) + Random.Shared.Next(150)), clock, export.Token);
            }
        }
        catch (Exception)
        {
            // Never return an HTTP error body, credential, real endpoint, or exception text to SDK diagnostics.
        }
        // Retry and accounting are owned by this bounded bridge. The SDK sees only the sanitized outcome.
        return new(HttpStatusCode.BadRequest);
    }

    private async Task<(Outcome Outcome, TimeSpan? Delay)> SendOnceAsync(ExportFence fence, HttpContent content, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(AttemptTimeout);
        HttpRequestMessage? request = null;
        try
        {
            var send = runtime.WithCurrent(value =>
            {
                if (!fence.Matches(value) || cancellationToken.IsCancellationRequested || value.Settings.Endpoint is not { } endpoint ||
                    !TelemetryDestinationPolicy.TryGetBaseAddress(endpoint, out var address) || !destination.Allows(address)) return null;

                request = new HttpRequestMessage(HttpMethod.Post, address.AbsoluteUri.TrimEnd('/') + (fence.Metrics ? "/v1/metrics" : "/v1/traces"));
                if (value.Settings.ProtectedCredential is { } ciphertext &&
                    (destination.CredentialHeader is not { } header ||
                     !secrets.TryUnprotect(ciphertext, SecretProtectionPurpose.TelemetryExportCredential, out var credential) ||
                     !TelemetryDestinationPolicy.IsValidCredential(credential) || !request.Headers.TryAddWithoutValidation(header, credential)))
                    return null;
                // Forward only SDK content, never ambient OTEL headers or propagation from the SDK request.
                request.Content = content;
                return client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            });
            if (send is null) return (Outcome.Failed, null);
            using var response = await send;
            if (response.StatusCode == HttpStatusCode.OK)
                return (await IsEmptyAsync(response, timeout.Token) ? Outcome.Accepted : Outcome.Unverified, null);
            if (response.StatusCode is not (HttpStatusCode.TooManyRequests or HttpStatusCode.BadGateway or
                HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout)) return (Outcome.Failed, null);
            var retry = response.Headers.RetryAfter;
            var delay = retry?.Delta ?? (retry?.Date is { } date ? date - clock.GetUtcNow() : null);
            return (Outcome.Retry, delay < TimeSpan.Zero ? TimeSpan.Zero : delay);
        }
        catch (HttpRequestException error) when (error.HttpRequestError is HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError)
        {
            return (Outcome.Retry, null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (Outcome.Retry, null);
        }
        finally
        {
            // The SDK owns this buffered request content, including across our retry attempts.
            if (request is not null) { request.Content = null; request.Dispose(); }
        }
    }

    private static async Task<bool> IsEmptyAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        // A 200 is never retried. Non-empty/unreadable success bodies may carry partial rejection;
        // 1.21.0 does not expose it, so report uncertainty without decoding or logging the response.
        if (response.Content.Headers.ContentLength is { } length) return length == 0;
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            return await stream.ReadAsync(new byte[1], cancellationToken) == 0;
        }
        catch (Exception) { return false; }
    }

    public void Dispose()
    {
        runtime.Changed -= CancelObsolete;
        client.Dispose();
    }

    private enum Outcome { Accepted, Unverified, Retry, Failed }

    private sealed class ExportOperation(ExportFence fence, CancellationTokenSource cancellation)
    {
        public ExportFence Fence { get; } = fence;
        public CancellationTokenSource Cancellation { get; } = cancellation;
        public bool Started { get; set; }
        public bool ResponseUnverified { get; set; }
    }

    private sealed class Bridge(OtlpTransport owner, bool metrics) : HttpMessageHandler
    {
        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken) =>
            SendAsync(request, cancellationToken).GetAwaiter().GetResult();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            owner.SendAsync(request.Content, metrics, cancellationToken);
    }
}
