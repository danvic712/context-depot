namespace ContextDepot.Domain.ActivityRecords;

/// <summary>Kind of knowledge delivered to the Agent.</summary>
public enum ActivityContentKind
{
    /// <summary>A structured context item.</summary>
    Context,

    /// <summary>A canonical Markdown document.</summary>
    Document
}
