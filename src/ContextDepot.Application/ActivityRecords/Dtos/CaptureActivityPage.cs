using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Snapshot metadata and one page of visible sessions or turns.</summary>
/// <typeparam name="T">The type of session or turn returned on this page.</typeparam>
/// <param name="AsOf">The database snapshot time in UTC.</param>
/// <param name="Enabled">Whether session memory is enabled.</param>
/// <param name="CurrentDay">The current calendar day (YYYY-MM-DD) in the requested time zone.</param>
/// <param name="RetentionHours">The current retention period in hours. Each turn has its own expiration time.</param>
/// <param name="Data">The requested page. Omitted when session memory is disabled.</param>
/// <param name="Session">The session summary recalculated for the current query. Only returned when listing turns.</param>
/// <param name="FocusIndex">The zero-based index of the requested turn on this page. Omitted when no turn was requested.</param>
/// <param name="QualityVersion">Supported capture quality contract version.</param>
/// <param name="Overview">Counts across all visible turns before result and reason filters.</param>
/// <param name="MatchedTurnCount">Matching turns across all pages.</param>
public sealed record CaptureActivityPage<T>(
    [property: Description("The database snapshot time in UTC.")] DateTimeOffset AsOf,
    [property: Description("Whether session memory is enabled.")] bool Enabled,
    [property: Description("The current calendar day (YYYY-MM-DD) in the requested time zone.")] DateOnly CurrentDay,
    [property: Description("The current retention period in hours. Each turn has its own expiration time.")] int RetentionHours,
    [property: Description("The requested page. Omitted when session memory is disabled.")] ActivityPage<T>? Data = null,
    [property: Description("The session summary recalculated for the current query. Only returned when listing turns.")] CaptureSessionView? Session = null,
    [property: Description("The zero-based index of the requested turn on this page. Omitted when no turn was requested.")] int? FocusIndex = null,
    [property: Description("Supported capture quality contract version.")] int? QualityVersion = null,
    [property: Description("Counts across all visible turns before result and reason filters.")] CaptureOverview? Overview = null,
    [property: Description("Matching turns across all pages.")] int? MatchedTurnCount = null);
