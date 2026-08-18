using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CmsSync.Core.Entities;

namespace CmsSync.Core.Ingestion;

public sealed class CmsEventValidator : ICmsEventValidator
{
    public const int MaximumBatchSize = 100;
    public const int MaximumEntityIdLength = 200;
    public const int MaximumPayloadBytes = 256 * 1024;

    public CmsEventValidationResult Validate(IReadOnlyList<CmsEventRequest>? events)
    {
        if (events is null || events.Count == 0)
        {
            return Invalid(-1, "batch", "At least one event is required.");
        }

        if (events.Count > MaximumBatchSize)
        {
            return Invalid(-1, "batch", $"A batch cannot contain more than {MaximumBatchSize} events.");
        }

        var validatedEvents = new List<ValidatedCmsEvent>(events.Count);
        var errors = new List<CmsEventValidationError>();

        for (var index = 0; index < events.Count; index++)
        {
            ValidateEvent(events[index], index, validatedEvents, errors);
        }

        return new CmsEventValidationResult(validatedEvents, errors);
    }

    private static void ValidateEvent(
        CmsEventRequest request,
        int index,
        List<ValidatedCmsEvent> validatedEvents,
        List<CmsEventValidationError> errors)
    {
        var initialErrorCount = errors.Count;
        var eventType = ParseType(request.Type);
        var entityId = request.Id?.Trim();

        if (eventType is null)
        {
            errors.Add(new(index, "type", "Type must be publish, delete, or unPublish."));
        }

        if (string.IsNullOrWhiteSpace(entityId))
        {
            errors.Add(new(index, "id", "Id is required."));
        }
        else if (entityId.Length > MaximumEntityIdLength)
        {
            errors.Add(new(index, "id", $"Id cannot exceed {MaximumEntityIdLength} characters."));
        }
        else if (entityId.Any(char.IsControl))
        {
            errors.Add(new(index, "id", "Id cannot contain control characters."));
        }

        if (request.Timestamp is null || request.Timestamp == default(DateTimeOffset))
        {
            errors.Add(new(index, "timestamp", "A valid timestamp is required."));
        }

        string? payloadJson = null;
        if (eventType is CmsEventType.Publish or CmsEventType.Unpublish)
        {
            if (request.Version is null or < 1)
            {
                errors.Add(new(index, "version", "Publish and unPublish events require a version greater than zero."));
            }

            if (request.Payload is null || request.Payload.Value.ValueKind != JsonValueKind.Object)
            {
                errors.Add(new(index, "payload", "Publish and unPublish events require a JSON object payload."));
            }
            else
            {
                payloadJson = CanonicalizePayload(request.Payload.Value);
                if (Encoding.UTF8.GetByteCount(payloadJson) > MaximumPayloadBytes)
                {
                    errors.Add(new(index, "payload", $"Payload cannot exceed {MaximumPayloadBytes} UTF-8 bytes."));
                }
            }
        }

        if (errors.Count != initialErrorCount)
        {
            return;
        }

        var occurredAt = request.Timestamp!.Value.ToUniversalTime();
        var fingerprint = CreateFingerprint(eventType!.Value, entityId!, request.Version, occurredAt, payloadJson);
        validatedEvents.Add(new(index, eventType.Value, entityId!, payloadJson, request.Version, occurredAt, fingerprint));
    }

    private static CmsEventType? ParseType(string? type)
    {
        return type?.Trim().ToUpperInvariant() switch
        {
            "PUBLISH" => CmsEventType.Publish,
            "DELETE" => CmsEventType.Delete,
            "UNPUBLISH" => CmsEventType.Unpublish,
            _ => null
        };
    }

    private static string CreateFingerprint(
        CmsEventType type,
        string entityId,
        int? version,
        DateTimeOffset occurredAt,
        string? payloadJson)
    {
        var source = string.Join('\n', type, entityId, version, occurredAt.ToString("O"), payloadJson);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source)));
    }

    private static string CanonicalizePayload(JsonElement payload)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            WriteCanonicalJson(writer, payload);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteCanonicalJson(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in element.EnumerateObject().OrderBy(item => item.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Name);
                    WriteCanonicalJson(writer, property.Value);
                }

                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray())
                {
                    WriteCanonicalJson(writer, item);
                }

                writer.WriteEndArray();
                break;
            case JsonValueKind.String:
                writer.WriteStringValue(element.GetString());
                break;
            case JsonValueKind.Number:
                writer.WriteRawValue(element.GetRawText(), skipInputValidation: true);
                break;
            case JsonValueKind.True:
                writer.WriteBooleanValue(true);
                break;
            case JsonValueKind.False:
                writer.WriteBooleanValue(false);
                break;
            case JsonValueKind.Null:
                writer.WriteNullValue();
                break;
            default:
                throw new JsonException($"Unsupported JSON value kind {element.ValueKind}.");
        }
    }

    private static CmsEventValidationResult Invalid(int index, string field, string message)
    {
        return new CmsEventValidationResult([], [new(index, field, message)]);
    }
}
