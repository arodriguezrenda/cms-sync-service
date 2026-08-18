namespace CmsSync.Core.Ingestion;

public interface ICmsEventProcessor
{
    Task<CmsBatchProcessingResult> ProcessAsync(
        IReadOnlyList<ValidatedCmsEvent> events,
        CancellationToken cancellationToken);
}
