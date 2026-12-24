using ContextDepot.Application.AgentSessions;
using System.ComponentModel;
using System.Text.Json.Serialization;

namespace ContextDepot.Application.Settings.Dtos;

/// <summary>Reasons for rejecting evidence.</summary>
/// <param name="InvalidEvidence">invalid_evidence counts invalid quotes or formats.</param>
/// <param name="SemanticMismatch">semantic_mismatch counts contradictions.</param>
/// <param name="InsufficientSupport">insufficient_support counts unsupported statements.</param>
/// <param name="SafetyRejected">safety_rejected counts safety failures.</param>
public sealed record CaptureRejectionReasons(
    [property: Description("invalid_evidence counts invalid quotes or formats."), JsonPropertyName(CaptureReason.InvalidEvidence)] long InvalidEvidence,
    [property: Description("semantic_mismatch counts contradictions."), JsonPropertyName(CaptureReason.SemanticMismatch)] long SemanticMismatch,
    [property: Description("insufficient_support counts unsupported statements."), JsonPropertyName(CaptureReason.InsufficientSupport)] long InsufficientSupport,
    [property: Description("safety_rejected counts safety failures."), JsonPropertyName(CaptureReason.SafetyRejected)] long SafetyRejected);
