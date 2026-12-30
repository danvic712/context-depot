using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ContextDepot.Infrastructure.AgentSessions;
using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Contracts;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.AgentSessions.Enums;
using ContextDepot.Application.Embeddings;
using ContextDepot.Application.SemanticRetrieval.Contracts;
using ContextDepot.Application.SemanticRetrieval.Dtos;
using ContextDepot.Infrastructure.RuntimeConfiguration;

namespace ContextDepot.Infrastructure.Repositories;

public sealed class SessionRoutingCandidateRepository(ScopedInferenceRuntimeSnapshot runtime,
    EmbeddingGeneratorService embeddings, ISemanticRetrievalRepository semantic,
    ISessionCaptureInboxRepository inbox, ISessionCaptureCallBudget budget,
    ISessionContentProtector protector, TimeProvider time, ICaptureMetrics? metrics = null) : ISessionRoutingCandidateRepository
{
    public async Task<RoutingCandidateSet> GetCandidatesAsync(RouteLease lease, AuthorizedWorkspaceSnapshot scope,
        CancellationToken cancellationToken)
    {
        if (scope.KeyId != lease.Locator.KeyId)
            return new([], Outcome: new("permanent_failure", ResultCode: "unauthorized"));
        var inline = InlineProject.IsInline(lease.ResolverVersion);
        var profile = runtime.Value.Embedding;
        // A correction requires an exact current subject. Embedding the previous project can only add noise.
        if (scope.Workspaces.Count is 0 or > 512 || profile is null ||
            !inline && RoutingEvidence.Analyze(lease.UserContent).Correction)
            return RoutingCandidatePolicy.Select(scope, lease.UserContent, new Dictionary<Guid, double>(), profile is not null, inline: inline);
        float[]? vector = null;
        if (lease.EncryptedRoutingVector is not null && lease.RoutingEmbeddingFingerprint == profile.ProfileFingerprint)
        {
            try
            {
                var json = protector.Unprotect(lease.EncryptedRoutingVector);
                vector = ReadVector(lease, json, profile.ProfileFingerprint, profile.Dimensions);
            }
            catch (Exception ex) when (ex is CryptographicException or JsonException or FormatException) { }
        }
        if (vector is null)
        {
            var reservation = await budget.TryReserveAsync(new(scope.KeyId, "route", lease.Locator.RouteId,
                lease.LeaseToken), ProviderCallKind.RoutingEmbedding, cancellationToken);
            if (reservation.Status != "granted") return new([], Outcome: SessionCapturePolicy.ReservationDecision(reservation));
            var generated = await CaptureCall.RunAsync(metrics, ProviderCallKind.RoutingEmbedding,
                () => embeddings.GenerateAsync([lease.UserContent], cancellationToken));
            vector = generated.Single().ToArray();
            if (vector.Length != profile.Dimensions || vector.Any(v => !float.IsFinite(v)))
                return new([], Outcome: new("transient_failure", ResultCode: "embedding_unavailable"));
            var json = JsonSerializer.Serialize(new StoredVector(lease.UserContentHash, profile.ProfileFingerprint, vector),
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
            if (Encoding.UTF8.GetByteCount(json) > 256 * 1024)
                return new([], Outcome: new("permanent_failure", ResultCode: "content_unavailable"));
            if (!await inbox.StoreRoutingVectorAsync(lease, protector.Protect(json), Hash(json), profile.ProfileFingerprint, cancellationToken))
                return new([], Outcome: new("transient_failure", ResultCode: "lease_lost"));
        }
        var ids = scope.Workspaces.Select(w => w.Id).Distinct().ToArray();
        var query = new SemanticCandidateQuery(ids, null, 129, time.GetUtcNow());
        var contexts = await semantic.FindContextCandidatesAsync(query, vector, cancellationToken);
        var documents = await semantic.FindDocumentCandidatesAsync(query, vector, cancellationToken);
        var scores = contexts.Where(c => ids.Contains(c.WorkspaceId))
            .Select(c => (c.WorkspaceId, c.Similarity)).Concat(documents
                .Where(c => ids.Contains(c.WorkspaceId)).Select(c => (c.WorkspaceId, c.Similarity))).ToArray();
        var truncated = contexts.Count >= 129 && contexts[128].Similarity >= .82 ||
                        documents.Count >= 129 && documents[128].Similarity >= .82;
        return RoutingCandidatePolicy.Select(scope, lease.UserContent,
            scores.GroupBy(s => s.WorkspaceId).ToDictionary(g => g.Key, g => g.Max(s => s.Similarity)), true, truncated, inline);
    }

    /// <summary>Reuse only an intact vector for the same original input and embedding profile.</summary>
    internal static float[]? ReadVector(RouteLease lease, string json, string fingerprint, int dimensions)
    {
        if (lease.RoutingEmbeddingFingerprint != fingerprint || Encoding.UTF8.GetByteCount(json) > 256 * 1024 ||
            Hash(json) != lease.RoutingVectorHash) return null;
        var stored = JsonSerializer.Deserialize<StoredVector>(json, JsonSerializerOptions.Web);
        return stored?.UserContentHash == lease.UserContentHash && stored.ProfileFingerprint == fingerprint &&
            stored.Vector is { } vector && vector.Length == dimensions && vector.All(float.IsFinite) ? vector : null;
    }

    private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    private sealed record StoredVector(string UserContentHash, string ProfileFingerprint, float[] Vector);
}
