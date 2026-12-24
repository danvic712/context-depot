using System.ComponentModel;

namespace ContextDepot.Application.Settings.Dtos;

/// <summary>Mutually exclusive counts of turns with candidates but no new knowledge.</summary>
/// <param name="ReuseOnly">Every candidate was reused.</param>
/// <param name="ReuseWithExclusions">Reuse alongside rejection or skipping.</param>
/// <param name="NoneAccepted">Every candidate was rejected or skipped.</param>
public sealed record CaptureWithoutCreatedBreakdown(
    [property: Description("All candidates reused.")] long ReuseOnly,
    [property: Description("Reuse with at least one rejection or skip.")] long ReuseWithExclusions,
    [property: Description("All candidates rejected or skipped.")] long NoneAccepted);
