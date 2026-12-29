using System.Text.Json;
using ContextDepot.Application.Settings;
using ContextDepot.Application.Settings.Contracts;
using ContextDepot.Application.Settings.Dtos;
using ContextDepot.Application.Settings.Validators;
using ContextDepot.Application.Shared.Exceptions;
using Moq;

namespace ContextDepot.Application.Tests.Settings;

public sealed class AgentSessionSettingsAppServiceTests
{
    [Theory]
    [InlineData("{}")]
    [InlineData("""{"EnableShortSummaries":true,"EnableVectorGapRecovery":false}""")]
    [InlineData("""{"EnableDecisionReview":false,"AllowCaptureEvidence":true}""")]
    [InlineData("""{"Enabled":false,"EnableInlineProjectRouting":true}""")]
    [InlineData("""{"AllowCaptureEvidence":true,"EnableInlineProjectRouting":false}""")]
    [InlineData("""{"Enabled":false,"AllowCaptureEvidence":false,"EnableInlineProjectRouting":false}""")]
    [InlineData("{\"Enabled\":true,\"AllowCaptureEvidence\":true}")]
    [InlineData("{\"Enabled\":null}")]
    public async Task Ambiguous_or_empty_update_is_invalid_and_never_writes(string json)
    {
        var repository = new Mock<IAgentSessionSettingsRepository>(MockBehavior.Strict);
        var request = JsonSerializer.Deserialize<SaveAgentSessionSettingsRequest>(json)!;
        var service = new AgentSessionSettingsAppService(repository.Object, new SaveAgentSessionSettingsRequestValidator(), new Publisher());
        var error = await Assert.ThrowsAsync<ContextDepotApplicationException>(() => service.SaveAsync(request, default));
        Assert.Equal(ApplicationErrorCodes.InvalidRequest, error.ErrorCode);
        repository.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("\"true\"")]
    [InlineData("1")]
    public void Non_boolean_request_is_rejected(string value) =>
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SaveAgentSessionSettingsRequest>(
            "{\"Enabled\":" + value + "}"));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Save_writes_explicit_boolean_then_reads_authoritative_value(bool enabled)
    {
        var sequence = new MockSequence();
        var repository = new Mock<IAgentSessionSettingsRepository>(MockBehavior.Strict);
        repository.InSequence(sequence).Setup(r => r.SaveAsync(new SaveAgentSessionSettingsRequest(enabled, null), default)).Returns(Task.CompletedTask);
        var authoritative = new AgentSessionSettingsDto(!enabled, false, true);
        repository.InSequence(sequence).Setup(r => r.GetAsync(default)).ReturnsAsync(authoritative);
        var service = new AgentSessionSettingsAppService(repository.Object, new SaveAgentSessionSettingsRequestValidator(), new Publisher());
        Assert.Same(authoritative, await service.SaveAsync(new(enabled), default));
        repository.VerifyAll();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Evidence_toggle_preserves_session_capture_and_returns_only_public_settings(bool allow)
    {
        var repository = new Mock<IAgentSessionSettingsRepository>(MockBehavior.Strict);
        repository.Setup(r => r.SaveAsync(new SaveAgentSessionSettingsRequest(null, allow), default)).Returns(Task.CompletedTask);
        repository.Setup(r => r.GetAsync(default)).ReturnsAsync(new AgentSessionSettingsDto(!allow, allow, true));
        var service = new AgentSessionSettingsAppService(repository.Object, new SaveAgentSessionSettingsRequestValidator(), new Publisher());
        var result = await service.SaveAsync(new(AllowCaptureEvidence: allow), default);
        Assert.Equal(allow, result.AllowCaptureEvidence);
        Assert.Equal(!allow, result.Enabled);
        Assert.False(result.AllowActivityEvidence);
        Assert.False(result.EnableWorkspaceRecovery);
        Assert.Equal(24, result.WorkspaceRecoveryHours);
        Assert.Equal(13, JsonSerializer.SerializeToElement(result).EnumerateObject().Count());
        repository.VerifyAll();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Inline_routing_saves_only_the_requested_switch(bool enabled)
    {
        var request = new SaveAgentSessionSettingsRequest(EnableInlineProjectRouting: enabled);
        var repository = new Mock<IAgentSessionSettingsRepository>(MockBehavior.Strict);
        repository.Setup(r => r.SaveAsync(request, default)).Returns(Task.CompletedTask);
        var saved = new AgentSessionSettingsDto(false, true, true, enabled);
        repository.Setup(r => r.GetAsync(default)).ReturnsAsync(saved);
        var service = new AgentSessionSettingsAppService(repository.Object, new SaveAgentSessionSettingsRequestValidator(), new Publisher());
        Assert.Equal(saved, await service.SaveAsync(request, default));
        repository.VerifyAll();
    }

    [Theory]
    [InlineData("""{"enableShortSummaries":true,"captureEvidenceAvailable":true}""")]
    [InlineData("""{"enabled":false,"enableEvidenceId":true}""")]
    public void Rejects_read_only_or_misspelled_switches_even_with_a_valid_change(string json) =>
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<SaveAgentSessionSettingsRequest>(json, JsonSerializerOptions.Web));

    [Fact]
    public async Task Save_failure_is_not_reported_as_success()
    {
        var repository = new Mock<IAgentSessionSettingsRepository>(MockBehavior.Strict);
        repository.Setup(r => r.SaveAsync(new SaveAgentSessionSettingsRequest(true, null), default)).ThrowsAsync(new InvalidOperationException("refresh failed"));
        var service = new AgentSessionSettingsAppService(repository.Object, new SaveAgentSessionSettingsRequestValidator(), new Publisher());
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveAsync(new(true), default));
        repository.Verify(r => r.GetAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Get_returns_database_value()
    {
        var repository = new Mock<IAgentSessionSettingsRepository>(MockBehavior.Strict);
        repository.Setup(r => r.GetAsync(default)).ReturnsAsync(new AgentSessionSettingsDto(false, false, false));
        var service = new AgentSessionSettingsAppService(repository.Object, new SaveAgentSessionSettingsRequestValidator(), new Publisher());
        Assert.False((await service.GetAsync(default)).Enabled);
    }

    private sealed class Publisher : IAgentSessionSettingsPublisher
    {
        public Task SaveAndPublishSessionAsync(SaveAgentSessionSettingsRequest request,
            Func<CancellationToken, Task> persist, CancellationToken cancellationToken) => persist(cancellationToken);
    }
}
