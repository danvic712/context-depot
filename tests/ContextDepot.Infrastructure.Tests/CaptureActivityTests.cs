using ContextDepot.Infrastructure.Jobs;
using ContextDepot.Infrastructure.Repositories;
using ContextDepot.Infrastructure.Telemetry;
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
    [Fact]
    public void Timeline_orders_original_receipts_and_separates_retry_from_observation()
    {
        var now = DateTimeOffset.UnixEpoch;
        var row = new CaptureReadRow
        {
            RouteId = Guid.NewGuid(), Status = "retry", Source = "pi", Slots = "", GroupId = "private",
            HasUser = true, HasAssistant = true, Waiting = true, Stage = "verification", Retry = now.AddMinutes(3)
        };
        var timeline = CaptureActivityTimeline.Timeline(row,
            new(now, now.AddSeconds(5), null, 2, 3, 0, "chat_unavailable", "private", "hash"),
            new(now.AddSeconds(3), now.AddSeconds(4), 1, null, 0, 0, 0),
            now.AddSeconds(2), now, now.AddMinutes(15));
        Assert.Equal(["assistant", "user", "routing", "handoff", "extraction", "verification"], timeline.Steps.Select(x => x.Stage));
        var retry = timeline.Steps.Last();
        Assert.Null(retry.At);
        Assert.Equal(3, retry.Attempts);
        Assert.Equal(row.Retry, retry.RetryAt);
        Assert.Equal("chat_unavailable", retry.Reason);
        Assert.DoesNotContain("private", JsonSerializer.Serialize(timeline));
        Assert.Null(timeline.Extractor);
    }

    [Theory]
    [InlineData("budget_wait", "budget_wait")]
    [InlineData("private", null)]
    [InlineData(null, null)]
    public void Promoted_retries_do_not_replay_route_errors(string? error, string? expected)
    {
        var now = DateTimeOffset.UnixEpoch;
        var row = new CaptureReadRow
        {
            RouteId = Guid.NewGuid(), Status = "retry", Source = "pi", Slots = "", GroupId = "one",
            HasUser = true, HasAssistant = true, Waiting = true, Stage = "verification", Retry = now.AddMinutes(1)
        };
        var timeline = CaptureActivityTimeline.Timeline(row, new(now, null, null, 1, 1, 0, error, null, null),
            new(now, now, 2, "routing_timeout", 0, 0, 0), now, now, now.AddMinutes(15));
        Assert.Equal(expected, timeline.Steps.Last().Reason);
        Assert.DoesNotContain(timeline.Steps, x => x.Stage == "extraction");
    }

    [Theory]
    [InlineData("waitingAssistant", "waitingAssistant")]
    [InlineData("unknown", "completion")]
    [InlineData("failed", "processing")]
    public void Missing_history_never_invents_successful_intermediate_steps(string status, string last)
    {
        var row = new CaptureReadRow { Source = "pi", Status = status, Slots = "", GroupId = "one", HasUser = true, Code = "private" };
        var steps = CaptureActivityTimeline.Timeline(row, null, null, null, null, DateTimeOffset.UtcNow).Steps;
        Assert.Equal(["user", last], steps.Select(x => x.Stage));
        Assert.All(steps, x => { Assert.Null(x.At); Assert.Null(x.Reason); });
    }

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
        var now = DateTimeOffset.UtcNow;
        var scope = new CaptureLocator(Guid.NewGuid(), Guid.NewGuid(), true, now.AddMinutes(15), now.AddDays(-1), now, filter);
        var scoped = CaptureSessionGroup.InScope(rows, "one", scope);
        var sql = CaptureSessionGroup.Query(scoped, filter).OrderByDescending(x => x.Last).ThenByDescending(x => x.Anchor)
            .Take(12).ToQueryString();
        foreach (var marker in new[] { "GROUP BY", "HAVING", "LIMIT", "workspace_access_grants", "revoked_at", "promoted", "skipped_incomplete" })
            Assert.Contains(marker, sql);
        Assert.Contains("\"Received\" >=", sql);
        Assert.Contains("\"Received\" <", sql);
        Assert.DoesNotContain("encrypted_content", sql);
        var anchor = new CaptureLocator(Guid.NewGuid(), Guid.NewGuid(), true, DateTimeOffset.UtcNow);
        var archive = CaptureRows.Archive(db, DateTimeOffset.UtcNow, 24,
            [anchor, anchor with { Id = Guid.NewGuid(), Route = false }]).ToQueryString();
        Assert.Contains("unnest(p.anchor,p.k,p.route)", archive);
        Assert.Contains("skipped_unauthorized", archive);
        Assert.DoesNotContain("encrypted_content", archive);
        Assert.Throws<ArgumentException>(() => CaptureRows.Archive(db, DateTimeOffset.UtcNow, 24, []));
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
        Assert.Equal(receipt.TurnReceiptId, links.ReadReference(new(trace, span), local.Attributes, DateTimeOffset.UtcNow)?.Id);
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
        await Assert.ThrowsAsync<ContextDepot.Application.Shared.Exceptions.ContextDepotApplicationException>(
            () => service.CandidateAsync(new("ref", 1), CancellationToken.None));
        await Assert.ThrowsAsync<ContextDepot.Application.Shared.Exceptions.ContextDepotApplicationException>(
            () => service.RelatedAsync(new("ref"), CancellationToken.None));
        access.AllowInternalAccess();
        foreach (var index in new[] { -1, 3 })
            await Assert.ThrowsAsync<ContextDepot.Application.Shared.Exceptions.ContextDepotApplicationException>(
                () => service.CandidateAsync(new("ref", index), CancellationToken.None));
        await Assert.ThrowsAsync<ContextDepot.Application.Shared.Exceptions.ContextDepotApplicationException>(
            () => service.SessionsAsync(new() { Result = "saved" }, CancellationToken.None));
        await Assert.ThrowsAsync<ContextDepot.Application.Shared.Exceptions.ContextDepotApplicationException>(
            () => service.SessionsAsync(new() { FromDay = "2026-01-01", ToDay = "2026-10-01" }, CancellationToken.None));
        await Assert.ThrowsAsync<ContextDepot.Application.Shared.Exceptions.ContextDepotApplicationException>(
            () => service.CallAsync("invalid", "invalid", CancellationToken.None));
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public void Turn_scope_rechecks_the_whole_session_inside_the_original_half_open_window()
    {
        var now = DateTimeOffset.UnixEpoch;
        var key = Guid.NewGuid();
        CaptureReadRow Row(DateTimeOffset received, string group = "one", bool created = true) => new()
        {
            Id = Guid.NewGuid(), KeyId = key, GroupId = group, Received = received, Expires = now.AddHours(2),
            Source = "codex", Slots = created ? "created" : "conflict", Status = created ? "created" : "noneAccepted",
            Created = created ? 1 : 0, Excluded = created ? 0 : 1
        };
        var from = now.AddHours(-1);
        var target = Row(from, created: false);
        var scope = new CaptureLocator(key, Guid.NewGuid(), true, now.AddMinutes(1), from, now, "hasCreated", "UTC");
        var links = new CaptureLinks(new EphemeralDataProtectionProvider());
        var token = links.Seal(CaptureLinks.Turn, CaptureActivityRepository.Locator(target, now, scope));
        var turn = Assert.IsType<CaptureLocator>(links.Read(CaptureLinks.Turn, token, now));
        Assert.Equal(scope with { Id = target.Id, Route = false, Until = now.AddMinutes(15) }, turn);
        var visible = new[] { target, Row(from.AddTicks(-1)), Row(now), Row(from, "other") };
        IQueryable<CaptureSessionGroup> Matching(IEnumerable<CaptureReadRow> rows) =>
            CaptureSessionGroup.Query(CaptureSessionGroup.InScope(rows.AsQueryable(), target.GroupId, turn), turn.Filter);
        Assert.Equal(2, Matching(visible.Append(Row(now.AddTicks(-1)))).Single().Total);
        Assert.Empty(Matching(visible));
    }

    [Theory]
    [InlineData("same_turn", "reuseOnly", 0, 1, false)]
    [InlineData("same_turn,created", "created", 1, 1, false)]
    [InlineData("conflict,same_turn", "reuseWithExclusions", 0, 1, false)]
    [InlineData("created,same_turn", "created", 1, 1, true)]
    [InlineData("reused,same_turn,same_turn", "reuseOnly", 0, 3, true)]
    public void Archived_same_turn_reuse_requires_a_prior_primary_candidate(
        string slots, string status, int created, int reused, bool valid)
    {
        var row = new CaptureReadRow { GroupId = "one", Source = "codex", Status = status,
            Slots = slots, Created = created, Reused = reused };
        var saved = CaptureLinks.ReadSnapshot(CaptureLinks.Snapshot(Guid.NewGuid(), row.Conclusion()));
        Assert.Equal(valid, saved is not null);
    }

    [Fact]
    public void Public_session_filters_match_the_query_and_unknown_codes_do_not_broaden_results()
    {
        var rows = Array.Empty<CaptureReadRow>().AsQueryable();
        foreach (var filter in new string?[] { null, "noCreated", "hasCreated", "hasExclusions",
            "unmatched", "waiting", "failed", "unknown" })
        {
            Assert.True(CaptureResultFilter.IsValid(filter));
            Assert.Empty(CaptureSessionGroup.Query(rows, filter));
        }
        Assert.False(CaptureResultFilter.IsValid("invalid"));
        Assert.Throws<ArgumentOutOfRangeException>(() => CaptureSessionGroup.Query(rows, "invalid"));
    }

    [Fact]
    public void Only_a_common_reason_is_summarized_and_archived()
    {
        var row = new CaptureReadRow { GroupId = "one", Source = "codex", Status = "noneAccepted",
            Slots = "conflict,conflict", Excluded = 2 };
        var saved = CaptureLinks.ReadSnapshot(CaptureLinks.Snapshot(null, row.Conclusion()));
        Assert.Equal("conflict", saved?.Result.Reason);
        Assert.Equal(2, saved!.Result.Candidates!.Length);
        var mixed = new CaptureReadRow { GroupId = "one", Source = "codex", Status = "noneAccepted",
            Slots = "conflict,invalid_evidence", Excluded = 2 };
        Assert.Null(mixed.Conclusion().Reason);
        var failed = new CaptureReadRow { GroupId = "one", Source = "codex", Status = "failed",
            Slots = "", Code = "retry_exhausted" };
        Assert.Equal("retry_exhausted", failed.Conclusion().Reason);
    }

    [Fact]
    public void Invalid_links_and_snapshots_are_isolated_and_never_publish_unknown_metadata()
    {
        var links = new CaptureLinks(new EphemeralDataProtectionProvider());
        var identity = new SpanIdentity(Guid.NewGuid().ToByteArray(), new byte[8]);
        var history = CaptureLinks.Snapshot(Guid.NewGuid(), new("failed", "retry_exhausted"));
        foreach (var damaged in new[] { "{", "{}", "[{}]", "[null]", """[{"key":"result","value":{}}]""" })
        {
            Assert.Null(links.ReadReference(identity, damaged, DateTimeOffset.UtcNow));
            Assert.Null(CaptureLinks.ReadSnapshot(damaged));
        }
        Assert.Equal("retry_exhausted", CaptureLinks.ReadSnapshot(history)?.Result.Reason);
        string Encode(string value) => JsonSerializer.Serialize(new[] { OtlpAttribute.Text("result", value) });
        Assert.Null(CaptureLinks.ReadSnapshot(Encode("{")));
        Assert.Null(CaptureLinks.ReadSnapshot(Encode("""{"Version":1,"Scope":"unbound","Result":null}""")));
        Assert.Null(CaptureLinks.ReadSnapshot(CaptureLinks.Snapshot(null, new("failed", "private"))));
        Assert.Null(CaptureLinks.ReadSnapshot(CaptureLinks.Snapshot(null, new("created", CreatedCount: 1))));
        Assert.Null(CaptureLinks.ReadSnapshot(CaptureLinks.Snapshot(null,
            new("noneAccepted", CreatedCount: 0, ReusedCount: 0, Candidates: [new(0, "skipped", "private")]))));
        Assert.Null(CaptureLinks.ReadSnapshot(CaptureLinks.Snapshot(null,
            new("created", CreatedCount: 2, ReusedCount: 0, Candidates: [new(0, "created")]))));
    }

    [Fact]
    public void Archived_mixed_results_keep_reasons_but_not_session_identity()
    {
        var row = new CaptureReadRow { GroupId = "private", Source = "codex", Status = "created",
            Created = 1, Reused = 1, Slots = "created,same_turn,conflict", Label = "private", Code = "private" };
        var json = CaptureLinks.Snapshot(Guid.NewGuid(), row.Conclusion());
        Assert.DoesNotContain("private", json);
        var snapshot = Assert.IsType<CaptureSnapshot>(CaptureLinks.ReadSnapshot(json));
        Assert.Equal("bound", snapshot.Scope);
        Assert.Equal("conflict", snapshot.Result.Candidates![2].Reason);
        Assert.Equal("reused", snapshot.Result.Candidates[1].Outcome);
        Assert.Equal(1, snapshot.Result.CreatedCount);
    }

    [Fact]
    public void Archive_resolves_both_hooks_to_one_result_without_crossing_keys_or_routes()
    {
        var row = new CaptureReadRow { KeyId = Guid.NewGuid(), UserId = Guid.NewGuid(), AssistantId = Guid.NewGuid(),
            GroupId = "", Source = "codex", Status = "created", Slots = "created,conflict", Created = 1 };
        var user = new CaptureLocator(row.KeyId, row.UserId!.Value, false, DateTimeOffset.UnixEpoch);
        Assert.Same(row, CaptureActivityWorker.Match([row], user));
        Assert.Same(row, CaptureActivityWorker.Match([row], user with { Id = row.AssistantId!.Value }));
        Assert.Null(CaptureActivityWorker.Match([row], user with { Key = Guid.NewGuid() }));
        Assert.Null(CaptureActivityWorker.Match([row], user with { Route = true }));
        var result = row.Conclusion();
        Assert.Equal(1, result.CreatedCount);
        Assert.Equal("conflict", result.Candidates![1].Reason);
    }

    [Fact]
    public void Damaged_metadata_is_isolated_and_a_missing_key_ring_can_recover_after_expiry()
    {
        var provider = new EphemeralDataProtectionProvider();
        var links = new CaptureLinks(provider);
        var key = Guid.NewGuid();
        var trace = Guid.NewGuid().ToByteArray();
        var span = trace[..8];
        var locator = new CaptureLocator(key, Guid.NewGuid(), true, DateTimeOffset.UnixEpoch);
        var token = links.Seal(CaptureLinks.Purpose(CaptureLinks.Pending, trace, span), locator);
        OtlpSpanEvent Item(string json, long due = 1) => new()
        {
            TraceId = trace, SpanId = span, EventIndex = 0, TimeUnixNano = due,
            Name = CaptureLinks.Pending, Attributes = json
        };
        var pending = Item(JsonSerializer.Serialize(new[] { OtlpAttribute.Text("anchor", token) }));
        var other = new CaptureLinks(new EphemeralDataProtectionProvider());
        string Parent(string id) => JsonSerializer.Serialize(new[] { OtlpAttribute.Text(ActivityTelemetry.Tool, "session_capture"),
            OtlpAttribute.Text(ActivityTelemetry.KeyId, id) });
        var parent = Parent(key.ToString());
        var batch = new[] { "not-a-uuid", key.ToString() }
            .Select(id => CaptureActivityWorker.Resolve(links, pending, Parent(id))).ToArray();
        Assert.Null(batch[0].Anchor);
        Assert.Equal(0, batch[0].RetryCount);
        Assert.Equal(locator, batch[1].Anchor);
        Assert.Equal(1, CaptureActivityWorker.Resolve(other, pending, parent).RetryCount);
        Assert.Equal(0, CaptureActivityWorker.Resolve(links, Item("[{}]"), parent).RetryCount);
        Assert.Null(CaptureActivityWorker.Resolve(links, pending, Parent(Guid.NewGuid().ToString())).Anchor);
        OtlpSpanEvent WithToken(string value, int count) => Item(JsonSerializer.Serialize(new[]
            { OtlpAttribute.Text("anchor", value), OtlpAttribute.Text("retries", count.ToString()) }));
        var purpose = CaptureLinks.Purpose(CaptureLinks.Pending, trace, span);
        Assert.Equal(0, CaptureActivityWorker.Resolve(links, WithToken("bad!", 0), parent).RetryCount);
        Assert.Equal(2, CaptureActivityWorker.Resolve(other, WithToken(token, 1), parent).RetryCount);
        var last = WithToken(token, CaptureActivityWorker.MaxDecryptionRetries);
        Assert.Equal(0, CaptureActivityWorker.Resolve(other, last, parent).RetryCount);
        Assert.Equal(locator, CaptureActivityWorker.Resolve(links, last, parent).Anchor);
        var invalidJson = provider.CreateProtector("ContextDepot.CaptureActivity.v1", purpose).Protect("{");
        Assert.Equal(0, CaptureActivityWorker.Resolve(links, WithToken(invalidJson, 0), parent).RetryCount);
        var original = new OtlpSpan
        {
            TraceId = trace, SpanId = span, Name = ActivityTelemetry.CallName, InstrumentationScope = ActivityTelemetry.Scope,
            Resource = "{}", Kind = 1, StartTimeUnixNano = 1, EndTimeUnixNano = 2, Events = [pending],
            Attributes = JsonSerializer.Serialize(new[] { OtlpAttribute.Text(ActivityTelemetry.Tool, "session_capture"),
                OtlpAttribute.Text(CaptureLinks.Reference, "sealed") })
        };
        Assert.True(OtlpSpanStore.IsReplay(original, [Item(pending.Attributes, 100)], original));
        Assert.True(OtlpSpanStore.IsReplay(original, [last], original));
        Assert.False(OtlpSpanStore.IsReplay(original, [Item("[]", 100)], original));
    }
}
