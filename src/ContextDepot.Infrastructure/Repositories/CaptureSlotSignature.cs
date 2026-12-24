namespace ContextDepot.Infrastructure.Repositories;

/// <summary>SQL-only join key and validated action labels for at most three slots.</summary>
internal sealed record CaptureSlotSignature(Guid Id, string Slots);
