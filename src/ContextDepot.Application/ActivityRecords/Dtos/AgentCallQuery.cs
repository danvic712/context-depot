using ContextDepot.Domain.ActivityRecords;
using ContextDepot.Application.Shared.Dtos;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>A validated call query with optional exact filters.</summary>
public sealed record AgentCallQuery(ActivityDateRange Dates, PaginationQuery Pagination, Guid? AccessKeyId,
    string? AgentSource, string? ToolName, ActivityOutcome? Outcome);
