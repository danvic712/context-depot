using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>A page of activity results with the evaluation time and known observation boundaries.</summary>
/// <typeparam name="T">The result type.</typeparam>
/// <param name="Items">The items in this page.</param>
/// <param name="TotalCount">The number of matching items before pagination.</param>
/// <param name="Page">The one-based page number.</param>
/// <param name="PageSize">The requested maximum number of items per page.</param>
/// <param name="AsOf">The server UTC time used to evaluate the query.</param>
/// <param name="Coverage">What is known about observation in the requested date interval.</param>
public sealed record DatedActivityPage<T>(
    IReadOnlyList<T> Items,
    long TotalCount,
    int Page,
    int PageSize,
    [property: Description("The server UTC time used to evaluate the query.")] DateTimeOffset AsOf,
    [property: Description("What is known about observation in the requested date interval.")] ActivityCoverage Coverage) : ActivityPage<T>(Items, TotalCount, Page, PageSize);
