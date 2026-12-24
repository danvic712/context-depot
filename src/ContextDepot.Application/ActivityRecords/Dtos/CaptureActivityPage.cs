namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Snapshot metadata and one page of visible sessions or turns; disabled responses omit data.</summary>
public sealed record CaptureActivityPage<T>(DateTimeOffset AsOf, bool Enabled, DateOnly CurrentDay, int RetentionHours,
    ActivityPage<T>? Data = null, CaptureSessionView? Session = null, int? FocusIndex = null);
