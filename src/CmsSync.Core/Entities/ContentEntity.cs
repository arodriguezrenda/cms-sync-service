namespace CmsSync.Core.Entities;

public sealed class ContentEntity
{
    public required string Id { get; set; }

    public int? LatestPublishedVersion { get; set; }

    public int LatestObservedVersion { get; set; }

    public string? LatestPublishedPayloadJson { get; set; }

    public bool IsCmsPublished { get; set; }

    public bool IsLocallyDisabled { get; set; }

    public DateTimeOffset LastCmsStateChangedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<ContentRevision> Revisions { get; } = [];
}
