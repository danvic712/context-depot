namespace ContextDepot.Application.Settings.Contracts;

/// <summary>The process-local, initialized collection decision for new tool calls.</summary>
public interface IActivityCollectionState
{
    /// <summary>Whether to observe new calls.</summary>
    bool CollectionEnabled { get; }
}
