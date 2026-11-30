namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>A single page of activity results.</summary>
/// <typeparam name="T">The result type.</typeparam>
/// <param name="Items">The items in this page.</param>
/// <param name="TotalCount">The number of matching items before pagination.</param>
/// <param name="Page">The one-based page number.</param>
/// <param name="PageSize">The requested maximum number of items per page.</param>
public record ActivityPage<T>(IReadOnlyList<T> Items, long TotalCount, int Page, int PageSize);
