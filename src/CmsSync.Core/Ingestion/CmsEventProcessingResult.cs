namespace CmsSync.Core.Ingestion;

public sealed record CmsEventProcessingResult(
    int EventIndex,
    string EntityId,
    string Type,
    int? Version,
    string Status,
    string? Error = null);
