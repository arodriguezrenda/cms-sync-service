namespace CmsSync.Core.Ingestion;

public sealed record CmsEventValidationResult(
    IReadOnlyList<ValidatedCmsEvent> Events,
    IReadOnlyList<CmsEventValidationError> Errors)
{
    public bool IsValid => Errors.Count == 0;
}
