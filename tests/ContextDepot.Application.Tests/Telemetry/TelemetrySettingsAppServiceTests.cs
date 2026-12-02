using ContextDepot.Application.DataProtection;
using ContextDepot.Application.DataProtection.Enums;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Application.Telemetry.Contracts;
using ContextDepot.Application.Telemetry.Dtos;
using ContextDepot.Application.Telemetry.Enums;
using ContextDepot.Application.Telemetry;
using Moq;

namespace ContextDepot.Application.Tests.Telemetry;

public sealed class TelemetrySettingsAppServiceTests
{
    [Theory]
    [InlineData("http://collector.example")]
    [InlineData("https://collector.example.other.test")]
    [InlineData("https://collector.example:4318")]
    [InlineData("https://user@collector.example")]
    [InlineData("https://collector.example/ingest?debug")]
    [InlineData("https://collector.example/ingest#")]
    [InlineData("https://collector.example/ingest/%2e%2e")]
    [InlineData("https://collector.example/ingest/../escape")]
    [InlineData("https://collector.example/ingest/v1/TRACES/")]
    [InlineData("https://collector.example/ingest/v1/metrics")]
    public async Task SaveAsync_RejectsUnsafeOrUnapprovedDestinationBeforePersistence(string endpoint)
    {
        var repository = new Mock<ITelemetrySettingsRepository>(MockBehavior.Strict);
        var service = new TelemetrySettingsAppService(repository.Object, new TelemetryDestinationPolicy(["https://collector.example"]), Mock.Of<ISecretProtector>(), new Publisher());
        var error = await Assert.ThrowsAsync<ContextDepotApplicationException>(() =>
            service.SaveAsync(Request(endpoint), CancellationToken.None));
        Assert.Equal(ApplicationErrorCodes.InvalidRequest, error.ErrorCode);
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SaveAsync_RejectsActivationWithoutAllowlistOrSelectedSignal()
    {
        var repository = new Mock<ITelemetrySettingsRepository>(MockBehavior.Strict);
        var service = new TelemetrySettingsAppService(repository.Object, new TelemetryDestinationPolicy([]), Mock.Of<ISecretProtector>(), new Publisher());
        await Assert.ThrowsAsync<ContextDepotApplicationException>(() => service.SaveAsync(Request("https://collector.example"), CancellationToken.None));
        service = new TelemetrySettingsAppService(repository.Object, new TelemetryDestinationPolicy(["https://collector.example"]), Mock.Of<ISecretProtector>(), new Publisher());
        await Assert.ThrowsAsync<ContextDepotApplicationException>(() =>
            service.SaveAsync(Request("https://collector.example") with { TracesEnabled = false, MetricsEnabled = false }, CancellationToken.None));
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SaveAsync_ProtectsReplacementAndDoesNotReturnCredential()
    {
        var (repository, secrets, service) = ServiceWithStoredCredential();
        secrets.Setup(protector => protector.Protect("Bearer example-token", SecretProtectionPurpose.TelemetryExportCredential))
            .Returns("encrypted-value");
        var request = Request("https://COLLECTOR.EXAMPLE:443/prefix/") with
        {
            CredentialAction = TelemetryCredentialAction.Replace, Credential = "Bearer example-token"
        };
        var result = await service.SaveAsync(request, CancellationToken.None);
        Assert.True(result.HasCredential);
        Assert.Equal("encrypted-value", repository.Current.ProtectedCredential);
        Assert.Equal("https://collector.example/prefix", result.Endpoint);
        Assert.Equal(8, result.Revision);
        Assert.DoesNotContain("example-token", request.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("encrypted-value", System.Text.Json.JsonSerializer.Serialize(result), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveAsync_CannotKeepCredentialAtNewPathButCanClearIt()
    {
        var (repository, secrets, service) = ServiceWithStoredCredential();
        var request = Request("https://collector.example/next");
        await Assert.ThrowsAsync<ContextDepotApplicationException>(() => service.SaveAsync(request, CancellationToken.None));
        Assert.Equal("protected-original", repository.Current.ProtectedCredential);
        var result = await service.SaveAsync(request with { CredentialAction = TelemetryCredentialAction.Clear }, CancellationToken.None);
        Assert.False(result.HasCredential);
        Assert.Null(repository.Current.ProtectedCredential);
        secrets.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SaveAsync_RejectsCredentialHeaderInjectionBeforePersistence()
    {
        var repository = new Mock<ITelemetrySettingsRepository>(MockBehavior.Strict);
        var service = new TelemetrySettingsAppService(repository.Object, new TelemetryDestinationPolicy(["https://collector.example"]), Mock.Of<ISecretProtector>(), new Publisher());
        await Assert.ThrowsAsync<ContextDepotApplicationException>(() => service.SaveAsync(Request("https://collector.example") with
        {
            CredentialAction = TelemetryCredentialAction.Replace, Credential = "Bearer token\r\nHost: example.test"
        }, CancellationToken.None));
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public void Destination_DeploymentCannotConfigureTransportControlHeaders()
    {
        var origin = new Uri("https://collector.example");
        Assert.False(new TelemetryDestinationPolicy([origin.AbsoluteUri], "Host").Allows(origin));
        Assert.True(new TelemetryDestinationPolicy([origin.AbsoluteUri], "x-api-key").Allows(origin));
    }

    private static SaveTelemetrySettingsRequest Request(string endpoint) => new()
        { Enabled = true, Endpoint = endpoint, TracesEnabled = true, MetricsEnabled = true, Revision = 7 };

    private static (Repository Repository, Mock<ISecretProtector> Secrets, TelemetrySettingsAppService Service) ServiceWithStoredCredential()
    {
        var repository = new Repository();
        var secrets = new Mock<ISecretProtector>(MockBehavior.Strict);
        return (repository, secrets, new TelemetrySettingsAppService(repository, new TelemetryDestinationPolicy(["https://collector.example"]), secrets.Object, new Publisher()));
    }

    private sealed class Repository : ITelemetrySettingsRepository
    {
        public StoredTelemetrySettings Current { get; private set; } = new(true, "https://collector.example/prefix", true, true, 7, "protected-original");
        public Task<StoredTelemetrySettings> GetAsync(CancellationToken cancellationToken) => Task.FromResult(Current);
        public Task<TelemetrySettingsCommit> SaveAsync(long revision, Func<StoredTelemetrySettings, StoredTelemetrySettings> update, CancellationToken cancellationToken)
        {
            Assert.Equal(Current.Revision, revision);
            Current = update(Current) with { Revision = Current.Revision + 1 };
            return Task.FromResult(new TelemetrySettingsCommit(Current, false, false, 0));
        }
    }
    private sealed class Publisher : ITelemetrySettingsPublisher
    {
        public async Task<StoredTelemetrySettings> SaveAndPublishTelemetryAsync(Func<CancellationToken, Task<TelemetrySettingsCommit>> persist,
            CancellationToken cancellationToken) => (await persist(cancellationToken)).Settings;
    }

}
