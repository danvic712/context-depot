using System.Data;
using ContextDepot.Application.Settings.Dtos;
using ContextDepot.Infrastructure.Access;
using ContextDepot.Infrastructure.Repositories;
using ContextDepot.Infrastructure.RuntimeConfiguration;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextDepot.Infrastructure.Tests;

public sealed class ReviewEvidenceSettingsTests
{
    [Fact]
    public void Migration_seeds_both_defaults_preserves_existing_rows_and_removes_unknown_keys_on_rollback()
    {
        using var db = new ContextDepotDbContext(new DbContextOptionsBuilder<ContextDepotDbContext>()
            .UseNpgsql("Host=localhost;Database=model_only;Username=model_only").Options, new WorkspaceAccessContext());
        const string previous = "20261212054331_KnowledgeReview";
        const string current = "20261213090000_AddReviewEvidenceSettings";
        var migrator = db.GetService<IMigrator>();
        var up = migrator.GenerateScript(previous, current);
        Assert.Contains("INSERT INTO public.application_settings", up);
        Assert.Contains("'KnowledgeReview:AllowCaptureEvidence', 'false'::jsonb", up);
        Assert.Contains("'KnowledgeReview:FingerprintKey', '\"\"'::jsonb", up);
        Assert.Contains("ON CONFLICT (normalized_key) DO NOTHING", up);
        var down = migrator.GenerateScript(current, previous);
        Assert.Contains("DELETE FROM public.application_settings", down);
        Assert.Contains("knowledgereview:allowcaptureevidence", down);
        Assert.Contains("knowledgereview:fingerprintkey", down);
        Assert.DoesNotContain("DROP TABLE", down);
        var pending = ReviewFingerprintKey.Uninitialized(db).ToQueryString();
        Assert.Contains(ReviewEvidenceSettings.SecretKey, pending);
        Assert.Contains("'\"\"'", pending);
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Equal(ConnectionState.Closed, db.Database.GetDbConnection().State);
    }

    [Fact]
    public void Missing_rows_or_unreadable_key_do_not_hide_the_session_switch_or_imply_readiness()
    {
        var keys = new ReviewFingerprintKey(new EphemeralDataProtectionProvider());
        var values = AgentSessionSettingsRepository.CaptureKeys.ToDictionary(key => key, _ => "false");
        values[AgentSessionSettingsRepository.EnabledKey] = "true";
        AgentSessionSettingsDto Read() => AgentSessionSettingsRepository.Read(values, keys);
        Assert.Equal(new AgentSessionSettingsDto(true, false, false), Read());
        values[AgentSessionSettingsRepository.InlineKey] = "true";
        Assert.True(Read().EnableInlineProjectRouting);
        values[AgentSessionSettingsRepository.InlineKey] = "false";
        values[ReviewEvidenceSettings.SecretKey] = keys.CreateProtectedKey();
        Assert.Equal(new AgentSessionSettingsDto(true, false, false), Read());
        values[ReviewEvidenceSettings.EnabledKey] = "false";
        Assert.Equal(new AgentSessionSettingsDto(true, false, true), Read());
        values[ReviewEvidenceSettings.EnabledKey] = "true";
        Assert.Equal(new AgentSessionSettingsDto(true, true, true), Read());
        values[ReviewEvidenceSettings.SecretKey] = "\"corrupt\"";
        Assert.Equal(new AgentSessionSettingsDto(true, true, false), Read());
        values.Remove(ReviewEvidenceSettings.SecretKey);
        Assert.Equal(new AgentSessionSettingsDto(true, true, false), Read());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Local_revocation_survives_request_cancellation_and_lost_acknowledgement(bool acknowledgementLost)
    {
        var review = new ReviewEvidenceSettings(new(new EphemeralDataProtectionProvider()), NullLogger<ReviewEvidenceSettings>.Instance);
        review.Authorize(review.Keys.ReadKey(review.Keys.CreateProtectedKey()));
        Assert.NotNull(review.FingerprintKey);
        await using var services = new ServiceCollection().AddSingleton(review).BuildServiceProvider();
        var configuration = new DatabaseApplicationSettingsConfigurationProvider();
        var publisher = new DatabaseApplicationSettingsSnapshotLoader(services.GetRequiredService<IServiceScopeFactory>(),
            configuration, new(), NullLogger<DatabaseApplicationSettingsSnapshotLoader>.Instance);
        using var request = new CancellationTokenSource();
        var save = publisher.SaveAndPublishSessionAsync(new(AllowCaptureEvidence: false), token =>
        {
            request.Cancel();
            return acknowledgementLost ? Task.FromCanceled(token) : Task.CompletedTask;
        }, request.Token);
        if (acknowledgementLost) await Assert.ThrowsAnyAsync<OperationCanceledException>(() => save);
        else await save;
        Assert.Null(review.FingerprintKey);
        Assert.False(configuration.TryGet(ReviewEvidenceSettings.SecretKey, out _));
        await publisher.SaveAndPublishSessionAsync(new(Enabled: true), _ => Task.CompletedTask, default);
        Assert.True(configuration.TryGet(AgentSessionSettingsRepository.EnabledKey, out var enabled));
        Assert.Equal("true", enabled);
        Assert.Null(review.FingerprintKey);
    }
}
