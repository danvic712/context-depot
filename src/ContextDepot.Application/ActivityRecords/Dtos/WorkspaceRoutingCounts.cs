using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Automatic routing outcomes across the visible range.</summary>
public sealed record WorkspaceRoutingCounts(
    [property: Description("First decisions excluding technical and protected skips.")] int Eligible,
    [property: Description("Initially resolved turns.")] int First,
    [property: Description("Currently bound turns.")] int Current,
    [property: Description("Turns awaiting workspace confirmation.")] int Waiting,
    [property: Description("Recovered and handed off turns.")] int Recovered,
    [property: Description("Recovery attempts handed off or terminated.")] int Finished);
