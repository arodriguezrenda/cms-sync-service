namespace CmsSync.Core.Entities;

public sealed class CmsEventRecord
{
    public long Id { get; set; }

    public required string Fingerprint { get; set; }

    public required string EntityId { get; set; }

    public CmsEventType Type { get; set; }

    public int? Version { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    public DateTimeOffset ProcessedAt { get; set; }

    public CmsEventOutcome Outcome { get; set; }
}
