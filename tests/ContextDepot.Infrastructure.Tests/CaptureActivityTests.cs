using System.Text.Json;
using ContextDepot.Application.ActivityRecords;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Domain.Telemetry;
using ContextDepot.Infrastructure.Access;
using ContextDepot.Infrastructure.ActivityRecords;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace ContextDepot.Infrastructure.Tests;

public sealed class CaptureActivityTests
{
    [Theory]
    [InlineData("noCreated")]
    [InlineData("hasExclusions")]
    [InlineData("waiting")]
    public void Session_page_translates_without_reading_payloads(string filter)
    {
        using var db = new ContextDepotDbContext(
            new DbContextOptionsBuilder<ContextDepotDbContext>().UseNpgsql("Host=localhost;Database=unused").Options,
            new WorkspaceAccessContext());
        var rows = CaptureRows.Query(db, DateTimeOffset.UtcNow, 24);
        var sql = CaptureSessionGroup.Query(rows, filter).OrderByDescending(x => x.Last).ThenByDescending(x => x.Anchor)
            .Take(12).ToQueryString();
        foreach (var marker in new[] { "GROUP BY", "HAVING", "LIMIT", "workspace_access_grants", "revoked_at", "promoted", "skipped_incomplete" })
            Assert.Contains(marker, sql);
        Assert.DoesNotContain("encrypted_content", sql);
        var anchor = new CaptureLocator(Guid.NewGuid(), Guid.NewGuid(), true, DateTimeOffset.UtcNow);
        Assert.Contains("anchor", CaptureRows.Query(db, DateTimeOffset.UtcNow, 24, anchor, true).ToQueryString());
        Assert.Throws<ArgumentNullException>(() => CaptureRows.Query(db, DateTimeOffset.UtcNow, 24, archive: true));
    }

    [Fact]
    public void Local_anchor_is_bound_to_invocation_and_never_exported()
    {
        var links = new CaptureLinks(new EphemeralDataProtectionProvider());
        var trace = Guid.NewGuid().ToByteArray();
        var span = trace[..8];
        var key = Guid.NewGuid();
        var receipt = new SessionCaptureReceipt("accepted", Guid.NewGuid(), Guid.NewGuid()) { LinkUntil = DateTimeOffset.UtcNow.AddMinutes(1) };
        var original = new OtlpSpan
        {
            TraceId = trace, SpanId = span, Name = ActivityTelemetry.CallName, InstrumentationScope = ActivityTelemetry.Scope,
            Resource = "{}", Attributes = "[]", Kind = 1, StartTimeUnixNano = 1, EndTimeUnixNano = 2
        };
        var local = links.Local(original, key, receipt);
        Assert.Empty(original.Events);
        Assert.Equal("[]", original.Attributes);
        Assert.DoesNotContain(receipt.TurnReceiptId.ToString()!, local.Attributes);
        var token = CaptureLinks.Value(local.Attributes, CaptureLinks.Reference);
        var purpose = CaptureLinks.Purpose(CaptureLinks.Reference, trace, span);
        Assert.Equal(receipt.TurnReceiptId, links.Read(purpose, token, DateTimeOffset.UtcNow)?.Id);
        Assert.Null(links.Read(purpose, token, receipt.LinkUntil.Value));
        Assert.Null(links.Read(CaptureLinks.Purpose(CaptureLinks.Reference, trace, new byte[8]), token, DateTimeOffset.UtcNow));
        var item = Assert.Single(local.Events);
        Assert.Equal(CaptureLinks.Pending, item.Name);
        Assert.Equal(receipt.TurnReceiptId, links.FinalizationAnchor(item)?.Id);
        var expired = receipt with { LinkUntil = DateTimeOffset.UtcNow.AddHours(-1) };
        var old = links.Local(original, key, expired);
        Assert.Null(links.Read(purpose, CaptureLinks.Value(old.Attributes, CaptureLinks.Reference), DateTimeOffset.UtcNow));
        Assert.Equal(receipt.TurnReceiptId, links.FinalizationAnchor(Assert.Single(old.Events))?.Id);
        var explicitCall = links.Local(original, key, receipt with { TurnReceiptId = null });
        var locator = links.FinalizationAnchor(Assert.Single(explicitCall.Events));
        Assert.Equal(receipt.ReceiptId, locator?.Id);
        Assert.False(locator!.Route);
        Assert.Null(links.Read(purpose, CaptureLinks.Value(item.Attributes,"anchor"), DateTimeOffset.UtcNow));
        Assert.DoesNotContain("linkUntil", JsonSerializer.Serialize(receipt, JsonSerializerOptions.Web));
        Assert.Equal(CaptureLinks.Final, Assert.Single(links.Local(original, key, new("disabled")).Events).Name);
    }

    [Fact]
    public void Session_filters_are_applied_after_grouping_all_visible_turns()
    {
        var rows = new[]
        {
            new CaptureReadRow { GroupId = "one", Source = "codex", Slots = "created", Status = "created", Created = 1 },
            new CaptureReadRow { GroupId = "one", Source = "codex", Slots = "conflict", Status = "noneAccepted", Excluded = 1 },
            new CaptureReadRow { GroupId = "two", Source = "pi", Slots = "reused", Status = "reuseOnly", Reused = 1 },
            new CaptureReadRow { GroupId = "three", Source = "pi", Slots = "", Status = "waitingUser", Waiting = true },
            new CaptureReadRow { GroupId = "four", Source = "pi", Slots = "", Status = "failed" },
            new CaptureReadRow { GroupId = "five", Source = "pi", Slots = "", Status = "unknown" }
        }.AsQueryable();
        Assert.Equal("two", CaptureSessionGroup.Query(rows, "noCreated").Single().GroupId);
        Assert.Equal(2, CaptureSessionGroup.Query(rows, "hasExclusions").Single().Total);
        Assert.Equal(1, CaptureSessionGroup.Query(rows, "hasCreated").Single().Excluded);
        Assert.Equal("three", CaptureSessionGroup.Query(rows, "waiting").Single().GroupId);
        Assert.Equal("four", CaptureSessionGroup.Query(rows, "failed").Single().GroupId);
        Assert.Equal("five", CaptureSessionGroup.Query(rows, "unknown").Single().GroupId);
    }

    [Fact]
    public async Task Diagnostics_reject_untrusted_access_and_invalid_filters_before_reading()
    {
        var repository = new Moq.Mock<ContextDepot.Application.ActivityRecords.Contracts.ICaptureActivityRepository>(Moq.MockBehavior.Strict);
        var access = new WorkspaceAccessContext();
        var service = new CaptureActivityAppService(repository.Object, access);
        await Assert.ThrowsAsync<ContextDepot.Application.Shared.Exceptions.ContextDepotApplicationException>(
            () => service.SessionsAsync(new(), CancellationToken.None));
        access.AllowInternalAccess();
        await Assert.ThrowsAsync<ContextDepot.Application.Shared.Exceptions.ContextDepotApplicationException>(
            () => service.SessionsAsync(new() { Result = "saved" }, CancellationToken.None));
        await Assert.ThrowsAsync<ContextDepot.Application.Shared.Exceptions.ContextDepotApplicationException>(
            () => service.SessionsAsync(new() { FromDay = "2026-01-01", ToDay = "2026-10-01" }, CancellationToken.None));
        await Assert.ThrowsAsync<ContextDepot.Application.Shared.Exceptions.ContextDepotApplicationException>(
            () => service.CallAsync("invalid", "invalid", CancellationToken.None));
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public void Archived_mixed_results_keep_reasons_but_not_session_identity()
    {
        var row = new CaptureReadRow { GroupId = "private", Source = "codex", Status = "created",
            Created = 1, Reused = 1, Slots = "created,same_turn,conflict", Label = "private", Code = "private" };
        var json = CaptureLinks.Snapshot(Guid.NewGuid(), row.Conclusion());
        Assert.DoesNotContain("private", json);
        var snapshot = JsonSerializer.Deserialize<CaptureSnapshot>(CaptureLinks.Value(json, "result")!)!;
        Assert.Equal("bound", snapshot.Scope);
        Assert.Equal("conflict", snapshot.Result.Candidates![2].Reason);
        Assert.Equal("reused", snapshot.Result.Candidates[1].Outcome);
        Assert.Equal(1, snapshot.Result.CreatedCount);
    }
}
