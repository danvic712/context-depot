using System.ComponentModel;
using ContextDepot.Application.Shared.Dtos;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Short-lived session locator and optional turn to bring into view.</summary>
public sealed record CaptureTurnsQuery : PaginationQuery
{
    /// <summary>An opaque session reference valid for up to 15 minutes. Repeat the query after it expires.</summary>
    [Description("An opaque session reference valid for up to 15 minutes. Repeat the query after it expires.")]
    public required string SessionRef { get; init; }

    /// <summary>An optional short-lived reference to a turn in this session. Its page takes precedence over the requested page number.</summary>
    [Description("An optional short-lived reference to a turn in this session. Its page takes precedence over the requested page number.")]
    public string? FocusTurnRef { get; init; }
}
