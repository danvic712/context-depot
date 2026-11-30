namespace ContextDepot.Domain.ActivityRecords;

/// <summary>Form in which the invocation returned knowledge.</summary>
public enum KnowledgePresentation
{
    /// <summary>Structured context returned in bootstrap, search or recall results.</summary>
    ContextResult,

    /// <summary>Full structured context returned by `context_get`.</summary>
    ContextDetail,

    /// <summary>A Markdown section excerpt returned in bootstrap, search or recall results.</summary>
    Excerpt,

    /// <summary>The full canonical Markdown document returned by `document_get`.</summary>
    FullDocument
}
