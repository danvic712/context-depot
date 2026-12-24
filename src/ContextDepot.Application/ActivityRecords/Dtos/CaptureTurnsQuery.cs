using ContextDepot.Application.Shared.Dtos;
namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Short-lived session locator and optional turn to bring into view.</summary>
public sealed record CaptureTurnsQuery : PaginationQuery
{
    /// <summary>Opaque reference from the session page or call detail.</summary>
    public required string SessionRef { get; init; }
    /// <summary>Optional locator taking precedence over the page number.</summary>
    public string? FocusTurnRef { get; init; }
}
