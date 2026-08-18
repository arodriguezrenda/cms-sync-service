using System.Text.Json;

namespace CmsSync.Core.Ingestion;

public sealed record CmsEventRequest(
    string? Type,
    string? Id,
    JsonElement? Payload,
    int? Version,
    DateTimeOffset? Timestamp);
