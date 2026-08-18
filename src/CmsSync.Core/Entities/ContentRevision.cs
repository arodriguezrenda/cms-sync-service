namespace CmsSync.Core.Entities;

public sealed class ContentRevision
{
    public required string EntityId { get; set; }

    public int Version { get; set; }

    public required string PayloadJson { get; set; }

    public bool WasPublished { get; set; }

    public DateTimeOffset? PublishedAt { get; set; }

    public DateTimeOffset? UnpublishedAt { get; set; }

    public DateTimeOffset LastObservedAt { get; set; }

    public ContentEntity Entity { get; set; } = null!;
}
