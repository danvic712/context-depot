using ContextDepot.Domain.ActivityRecords;
using ContextDepot.Application.Shared.Dtos;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>A validated knowledge query; the repository resolves the identity's workspace in the same snapshot.</summary>
public sealed record KnowledgeActivityQuery(ActivityContentKind Type, Guid Id, ActivityDateRange Dates, string Version, PaginationQuery Pagination);
