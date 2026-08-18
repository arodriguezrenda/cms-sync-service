using CmsSync.Core.Entities;

namespace CmsSync.Core.Ingestion;

public sealed record ValidatedCmsEvent(
    int Index,
    CmsEventType Type,
    string EntityId,
    string? PayloadJson,
    int? Version,
    DateTimeOffset OccurredAt,
    string Fingerprint);
