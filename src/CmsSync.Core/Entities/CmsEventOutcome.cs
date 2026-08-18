namespace CmsSync.Core.Entities;

public enum CmsEventOutcome
{
    Processed = 1,
    IgnoredAsStale = 2,
    Rejected = 3
}
