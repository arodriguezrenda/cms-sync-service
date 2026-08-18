namespace CmsSync.Core.Ingestion;

public sealed record CmsEventValidationError(int EventIndex, string Field, string Message);
