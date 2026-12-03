using ContextDepot.Domain.ActivityRecords;
using ContextDepot.Application.Shared.Dtos;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>A validated call query with optional exact filters.</summary>
public sealed record AgentCallQuery(ActivityDateRange Dates, PaginationQuery Pagination, Guid? AccessKeyId,
    string? AgentSource, string? ToolName, ActivityOutcome? Outcome, AgentCallKnowledgeScope? Knowledge = null);

/// <summary>A validated knowledge identity and version to match against returned events.</summary>
public sealed record AgentCallKnowledgeScope(ActivityContentKind Type, Guid Id, string Version);
