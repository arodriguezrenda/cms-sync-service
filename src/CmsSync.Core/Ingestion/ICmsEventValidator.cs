namespace CmsSync.Core.Ingestion;

public interface ICmsEventValidator
{
    CmsEventValidationResult Validate(IReadOnlyList<CmsEventRequest>? events);
}
