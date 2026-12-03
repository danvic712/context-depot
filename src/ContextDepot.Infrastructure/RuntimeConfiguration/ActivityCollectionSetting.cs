namespace ContextDepot.Infrastructure.RuntimeConfiguration;

internal static class ActivityCollectionSetting
{
    public const string Key = "ActivityRecords:CollectionEnabled";
    public const string IncludeKnowledgeDetailsKey = "ActivityRecords:IncludeKnowledgeDetails";
    public const string TransitionKeyPrefix = "ActivityRecords:CollectionTransition:";
}
