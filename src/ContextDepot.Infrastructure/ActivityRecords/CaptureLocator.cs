namespace ContextDepot.Infrastructure.ActivityRecords;

/// <summary>Internal key-bound anchor. No user-supplied session or turn names in tokens.</summary>
internal sealed record CaptureLocator(Guid Key, Guid Id, bool Route, DateTimeOffset Until,
    DateTimeOffset? From = null, DateTimeOffset? To = null, string? Filter = null, string? Zone = null,
    string? Revision = null, int? Candidate = null, Guid? Target = null, Guid? Workspace = null, bool Unbound = false,
    string[]? Reasons = null, Guid? Issue = null, Guid? Confirmation = null, string? Basis = null);
