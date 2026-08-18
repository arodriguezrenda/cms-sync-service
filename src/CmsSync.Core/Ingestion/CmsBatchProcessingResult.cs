namespace CmsSync.Core.Ingestion;

public sealed record CmsBatchProcessingResult(IReadOnlyList<CmsEventProcessingResult> Results)
{
    public int Processed => Results.Count(result => result.Status == ProcessingStatuses.Processed);

    public int Duplicates => Results.Count(result => result.Status == ProcessingStatuses.Duplicate);

    public int Ignored => Results.Count(result => result.Status == ProcessingStatuses.IgnoredAsStale);

    public int Failed => Results.Count(result => result.Status == ProcessingStatuses.Failed);
}

public static class ProcessingStatuses
{
    public const string Processed = "processed";
    public const string Duplicate = "duplicate";
    public const string IgnoredAsStale = "ignored_stale";
    public const string Failed = "failed";
}
