namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>A historical reference to the access key used to authenticate a call.</summary>
/// <param name="Id">The access key identifier.</param>
/// <param name="Label">The current key name, if available.</param>
public sealed record ActivityAccessKey(Guid Id, string? Label);
