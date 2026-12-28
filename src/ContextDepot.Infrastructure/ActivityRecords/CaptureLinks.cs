using System.Security.Cryptography;
using System.Text.Json;
using ContextDepot.Application.ActivityRecords;
using ContextDepot.Application.ActivityRecords.Dtos;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Domain.Telemetry;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;

namespace ContextDepot.Infrastructure.ActivityRecords;

/// <summary>Protects transient locators under separate purposes for live reads, finalization and navigation.</summary>
internal sealed class CaptureLinks(IDataProtectionProvider provider)
{
    internal const string Pending = "context-depot.capture.pending";
    internal const string Final = "context-depot.capture.final";
    internal const string Reference = "context-depot.capture.ref";
    internal const string Session = "session";
    internal const string Turn = "turn";

    internal static string Purpose(string kind, byte[] trace, byte[] span) =>
        $"{kind}:{SpanIdentity.Format(trace)}:{SpanIdentity.Format(span)}";

    private IDataProtector Protector(string purpose) => provider.CreateProtector("ContextDepot.CaptureActivity.v1", purpose);

    internal string Seal(string purpose, CaptureLocator anchor) => Protector(purpose).Protect(JsonSerializer.Serialize(anchor));

    internal CaptureLocator? Read(string purpose, string? token, DateTimeOffset now)
    {
        if (token is not { Length: > 0 and <= 4096 }) return null;
        try
        {
            var anchor = JsonSerializer.Deserialize<CaptureLocator>(Protector(purpose).Unprotect(token));
            return anchor?.Until > now ? anchor : null;
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or FormatException) { return null; }
    }

    // A damaged optional link must never take a separately authorized result down with it.
    internal CaptureLocator? ReadReference(SpanIdentity identity, string attributes, DateTimeOffset now)
    {
        try
        {
            return Read(Purpose(Reference, identity.TraceId, identity.SpanId), Value(attributes, Reference), now);
        }
        catch (Exception ex) when (InvalidMetadata(ex)) { return null; }
    }

    internal static CaptureSnapshot? ReadSnapshot(string attributes)
    {
        try
        {
            if (Value(attributes, "result") is not { } json) return null;
            var saved = JsonSerializer.Deserialize<CaptureSnapshot>(json);
            return saved is { Version: 1, Result: not null } && saved.IsValid() ? saved : null;
        }
        catch (Exception ex) when (InvalidMetadata(ex)) { return null; }
    }

    private static bool InvalidMetadata(Exception ex) =>
        ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException;

    /// <summary>Only the archiver can open expired locators. Keep format errors distinct from unavailable keys.</summary>
    internal CaptureLocator? FinalizationAnchor(OtlpSpanEvent item)
    {
        if (item.Name != Pending || item.EventIndex != 0 ||
            Value(item.Attributes, "anchor") is not { Length: > 0 and <= 4096 } token) return null;
        var bytes = WebEncoders.Base64UrlDecode(token);
        if (bytes.Length < 20 || WebEncoders.Base64UrlEncode(bytes) != token) return null;
        var plaintext = Protector(Purpose(Pending, item.TraceId, item.SpanId)).Unprotect(bytes);
        return JsonSerializer.Deserialize<CaptureLocator>(plaintext);
    }

    internal static string? Value(string json, string key)
    {
        using var doc = JsonDocument.Parse(json);
        foreach (var item in doc.RootElement.EnumerateArray())
            if (item.GetProperty("key").GetString() == key)
                return item.GetProperty("value").GetProperty("stringValue").GetString();
        return null;
    }

    internal static string Snapshot(Guid? workspace, CaptureConclusion result) =>
        JsonSerializer.Serialize(new[] { OtlpAttribute.Text("result", JsonSerializer.Serialize(
            new CaptureSnapshot(1, workspace.HasValue ? "bound" : "unbound", workspace, result))) });

    // The export callback receives the original object. Only this copy enters local storage.
    internal OtlpSpan Local(OtlpSpan original, Guid key, SessionCaptureReceipt receipt)
    {
        var trace = original.TraceId;
        var span = original.SpanId;
        var attributes = JsonSerializer.Deserialize<List<OtlpAttribute>>(original.Attributes)!;
        string name, payload;
        if ((receipt.TurnReceiptId ?? receipt.ReceiptId) is Guid id && receipt.LinkUntil is { } until)
        {
            var anchor = new CaptureLocator(key, id, receipt.TurnReceiptId.HasValue, until);
            attributes.Add(OtlpAttribute.Text(Reference, Seal(Purpose(Reference, trace, span), anchor)));
            name = Pending;
            payload = JsonSerializer.Serialize(new[] { OtlpAttribute.Text("anchor", Seal(Purpose(Pending, trace, span), anchor)) });
        }
        else if (receipt is { ReceiptId: null, TurnReceiptId: null, Status: "disabled" or "skipped" })
        {
            name = Final;
            payload = Snapshot(null, new(receipt.Status == "disabled" ? "disabledAtAdmission" : "skippedAtAdmission"));
        }
        else return original;
        return new()
        {
            TraceId = trace, SpanId = span, ParentSpanId = original.ParentSpanId, Resource = original.Resource,
            InstrumentationScope = original.InstrumentationScope, Name = original.Name, Kind = original.Kind,
            StartTimeUnixNano = original.StartTimeUnixNano, EndTimeUnixNano = original.EndTimeUnixNano,
            Status = original.Status, Attributes = JsonSerializer.Serialize(attributes),
            Events = [new() { TraceId = trace, SpanId = span, EventIndex = 0, Name = name,
                TimeUnixNano = original.EndTimeUnixNano, Attributes = payload }]
        };
    }
}
