namespace ContextDepot.Application.AgentSessions.Enums;

/// <summary>Opt-in semantic prompts frozen when a v3 plan is created.</summary>
[Flags]
public enum CaptureReviewHints
{
    None = 0,
    ShortSummaries = 1,
    Decisions = 2
}
