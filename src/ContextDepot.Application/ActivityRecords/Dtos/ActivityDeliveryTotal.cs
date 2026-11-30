using ContextDepot.Application.Shared.Dtos;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Raw aggregation of delivery counts for one tool and presentation.</summary>
public sealed record ActivityDeliveryTotal(string ToolName, string Presentation, long Count, DateTimeOffset LastServedAt);
