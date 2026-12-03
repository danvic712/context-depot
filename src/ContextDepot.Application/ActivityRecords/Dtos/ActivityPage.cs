using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>A single page of activity results.</summary>
/// <typeparam name="T">The result type.</typeparam>
/// <param name="Items">The items in this page.</param>
/// <param name="TotalCount">The number of matching items before pagination.</param>
/// <param name="Page">The one-based page number.</param>
/// <param name="PageSize">The requested maximum number of items per page.</param>
public record ActivityPage<T>(
    [property: Description("The items in this page.")] IReadOnlyList<T> Items,
    [property: Description("The number of matching items before pagination.")] long TotalCount,
    [property: Description("The one-based page number.")] int Page,
    [property: Description("The requested maximum number of items per page.")] int PageSize);
