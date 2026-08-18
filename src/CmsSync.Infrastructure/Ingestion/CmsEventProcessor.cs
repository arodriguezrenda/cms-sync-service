using CmsSync.Core.Entities;
using CmsSync.Core.Ingestion;
using CmsSync.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CmsSync.Infrastructure.Ingestion;

public sealed partial class CmsEventProcessor(
    IDbContextFactory<CmsWriteDbContext> contextFactory,
    TimeProvider timeProvider,
    ILogger<CmsEventProcessor> logger) : ICmsEventProcessor
{
    public async Task<CmsBatchProcessingResult> ProcessAsync(
        IReadOnlyList<ValidatedCmsEvent> events,
        CancellationToken cancellationToken)
    {
        var results = new List<CmsEventProcessingResult>(events.Count);

        foreach (var cmsEvent in events)
        {
            results.Add(await ProcessOneAsync(cmsEvent, cancellationToken));
        }

        return new CmsBatchProcessingResult(results);
    }

    private async Task<CmsEventProcessingResult> ProcessOneAsync(
        ValidatedCmsEvent cmsEvent,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        if (await context.CmsEventRecords.AnyAsync(
                record => record.Fingerprint == cmsEvent.Fingerprint,
                cancellationToken))
        {
            LogDuplicateEvent(
                logger,
                cmsEvent.Type,
                cmsEvent.EntityId,
                cmsEvent.Version);

            return CreateResult(cmsEvent, ProcessingStatuses.Duplicate);
        }

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var applicationResult = await ApplyEventAsync(context, cmsEvent, cancellationToken);
            context.CmsEventRecords.Add(new CmsEventRecord
            {
                Fingerprint = cmsEvent.Fingerprint,
                EntityId = cmsEvent.EntityId,
                Type = cmsEvent.Type,
                Version = cmsEvent.Version,
                OccurredAt = cmsEvent.OccurredAt,
                ProcessedAt = timeProvider.GetUtcNow(),
                Outcome = applicationResult.Outcome
            });

            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            if (applicationResult.Error is null)
            {
                LogProcessedEvent(
                    logger,
                    cmsEvent.Type,
                    cmsEvent.EntityId,
                    cmsEvent.Version,
                    applicationResult.Outcome);
            }
            else
            {
                LogRejectedEvent(
                    logger,
                    cmsEvent.Type,
                    cmsEvent.EntityId,
                    cmsEvent.Version,
                    applicationResult.Error);
            }

            return CreateResult(cmsEvent, applicationResult.Status, applicationResult.Error);
        }
        catch (DbUpdateException exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            if (await WasProcessedByConcurrentRequestAsync(cmsEvent.Fingerprint, cancellationToken))
            {
                LogConcurrentEvent(logger, cmsEvent.Type, cmsEvent.EntityId, exception);
                return CreateResult(cmsEvent, ProcessingStatuses.Duplicate);
            }

            LogFailedEvent(logger, cmsEvent.Type, cmsEvent.EntityId, cmsEvent.Version, exception);
            return CreateResult(cmsEvent, ProcessingStatuses.Failed, "The event could not be persisted.");
        }
        catch (Exception exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            LogFailedEvent(logger, cmsEvent.Type, cmsEvent.EntityId, cmsEvent.Version, exception);

            return CreateResult(cmsEvent, ProcessingStatuses.Failed, "The event could not be persisted.");
        }
    }

    private async Task<EventApplicationResult> ApplyEventAsync(
        CmsWriteDbContext context,
        ValidatedCmsEvent cmsEvent,
        CancellationToken cancellationToken)
    {
        if (cmsEvent.Type != CmsEventType.Delete &&
            await HasNewerDeleteAsync(context, cmsEvent, cancellationToken))
        {
            return EventApplicationResult.Ignored;
        }

        return cmsEvent.Type switch
        {
            CmsEventType.Publish => await ApplyPublishAsync(context, cmsEvent, cancellationToken),
            CmsEventType.Unpublish => await ApplyUnpublishAsync(context, cmsEvent, cancellationToken),
            CmsEventType.Delete => await ApplyDeleteAsync(context, cmsEvent, cancellationToken),
            _ => throw new InvalidOperationException($"Unsupported CMS event type {cmsEvent.Type}.")
        };
    }

    private async Task<EventApplicationResult> ApplyPublishAsync(
        CmsWriteDbContext context,
        ValidatedCmsEvent cmsEvent,
        CancellationToken cancellationToken)
    {
        var version = cmsEvent.Version!.Value;
        var revision = await context.ContentRevisions.FindAsync(
            [cmsEvent.EntityId, version],
            cancellationToken);

        if (revision is not null && !PayloadMatches(revision, cmsEvent.PayloadJson!))
        {
            return EventApplicationResult.Rejected("A CMS version is immutable and already has a different payload.");
        }

        var entity = await GetOrCreateEntityAsync(context, cmsEvent, cancellationToken);

        if (revision is null)
        {
            revision = new ContentRevision
            {
                EntityId = cmsEvent.EntityId,
                Version = version,
                PayloadJson = cmsEvent.PayloadJson!,
                LastObservedAt = cmsEvent.OccurredAt
            };
            context.ContentRevisions.Add(revision);
        }

        revision.WasPublished = true;
        revision.PublishedAt ??= cmsEvent.OccurredAt;
        revision.LastObservedAt = Latest(revision.LastObservedAt, cmsEvent.OccurredAt);

        entity.LatestObservedVersion = Math.Max(entity.LatestObservedVersion, version);
        if (entity.LatestPublishedVersion is null || version > entity.LatestPublishedVersion)
        {
            entity.LatestPublishedVersion = version;
            entity.LatestPublishedPayloadJson = cmsEvent.PayloadJson;
        }

        if (cmsEvent.OccurredAt >= entity.LastCmsStateChangedAt)
        {
            entity.IsCmsPublished = true;
            entity.LastCmsStateChangedAt = cmsEvent.OccurredAt;
        }

        entity.UpdatedAt = timeProvider.GetUtcNow();
        return EventApplicationResult.Processed;
    }

    private async Task<EventApplicationResult> ApplyUnpublishAsync(
        CmsWriteDbContext context,
        ValidatedCmsEvent cmsEvent,
        CancellationToken cancellationToken)
    {
        var version = cmsEvent.Version!.Value;
        var revision = await context.ContentRevisions.FindAsync(
            [cmsEvent.EntityId, version],
            cancellationToken);

        if (revision is not null && !PayloadMatches(revision, cmsEvent.PayloadJson!))
        {
            return EventApplicationResult.Rejected("A CMS version is immutable and already has a different payload.");
        }

        var entity = await GetOrCreateEntityAsync(context, cmsEvent, cancellationToken);

        if (revision is null)
        {
            revision = new ContentRevision
            {
                EntityId = cmsEvent.EntityId,
                Version = version,
                PayloadJson = cmsEvent.PayloadJson!,
                LastObservedAt = cmsEvent.OccurredAt
            };
            context.ContentRevisions.Add(revision);
        }

        revision.UnpublishedAt = revision.UnpublishedAt is null
            ? cmsEvent.OccurredAt
            : Latest(revision.UnpublishedAt.Value, cmsEvent.OccurredAt);
        revision.LastObservedAt = Latest(revision.LastObservedAt, cmsEvent.OccurredAt);

        entity.LatestObservedVersion = Math.Max(entity.LatestObservedVersion, version);
        if (cmsEvent.OccurredAt >= entity.LastCmsStateChangedAt)
        {
            entity.IsCmsPublished = false;
            entity.LastCmsStateChangedAt = cmsEvent.OccurredAt;
        }

        entity.UpdatedAt = timeProvider.GetUtcNow();
        return EventApplicationResult.Processed;
    }

    private static async Task<EventApplicationResult> ApplyDeleteAsync(
        CmsWriteDbContext context,
        ValidatedCmsEvent cmsEvent,
        CancellationToken cancellationToken)
    {
        var entity = await context.ContentEntities.FindAsync([cmsEvent.EntityId], cancellationToken);
        if (entity is not null && cmsEvent.OccurredAt < entity.LastCmsStateChangedAt)
        {
            return EventApplicationResult.Ignored;
        }

        if (entity is not null)
        {
            context.ContentEntities.Remove(entity);
        }

        return EventApplicationResult.Processed;
    }

    private static async Task<ContentEntity> GetOrCreateEntityAsync(
        CmsWriteDbContext context,
        ValidatedCmsEvent cmsEvent,
        CancellationToken cancellationToken)
    {
        var entity = await context.ContentEntities.FindAsync([cmsEvent.EntityId], cancellationToken);
        if (entity is not null)
        {
            return entity;
        }

        entity = new ContentEntity
        {
            Id = cmsEvent.EntityId,
            LatestObservedVersion = 0,
            IsCmsPublished = false,
            IsLocallyDisabled = false,
            LastCmsStateChangedAt = DateTimeOffset.MinValue,
            UpdatedAt = DateTimeOffset.MinValue
        };
        context.ContentEntities.Add(entity);
        return entity;
    }

    private static Task<bool> HasNewerDeleteAsync(
        CmsWriteDbContext context,
        ValidatedCmsEvent cmsEvent,
        CancellationToken cancellationToken)
    {
        return context.CmsEventRecords.AnyAsync(
            record => record.EntityId == cmsEvent.EntityId &&
                      record.Type == CmsEventType.Delete &&
                      record.Outcome == CmsEventOutcome.Processed &&
                      record.OccurredAt >= cmsEvent.OccurredAt,
            cancellationToken);
    }

    private async Task<bool> WasProcessedByConcurrentRequestAsync(
        string fingerprint,
        CancellationToken cancellationToken)
    {
        await using var verificationContext = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await verificationContext.CmsEventRecords.AsNoTracking().AnyAsync(
            record => record.Fingerprint == fingerprint,
            cancellationToken);
    }

    private static bool PayloadMatches(ContentRevision revision, string payloadJson)
    {
        return string.Equals(revision.PayloadJson, payloadJson, StringComparison.Ordinal);
    }

    private static DateTimeOffset Latest(DateTimeOffset left, DateTimeOffset right)
    {
        return left >= right ? left : right;
    }

    private static CmsEventProcessingResult CreateResult(
        ValidatedCmsEvent cmsEvent,
        string status,
        string? error = null)
    {
        return new CmsEventProcessingResult(
            cmsEvent.Index,
            cmsEvent.EntityId,
            cmsEvent.Type.ToString().ToLowerInvariant(),
            cmsEvent.Version,
            status,
            error);
    }

    private sealed record EventApplicationResult(CmsEventOutcome Outcome, string Status, string? Error = null)
    {
        public static EventApplicationResult Processed { get; } =
            new(CmsEventOutcome.Processed, ProcessingStatuses.Processed);

        public static EventApplicationResult Ignored { get; } =
            new(CmsEventOutcome.IgnoredAsStale, ProcessingStatuses.IgnoredAsStale);

        public static EventApplicationResult Rejected(string error) =>
            new(CmsEventOutcome.Rejected, ProcessingStatuses.Failed, error);
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Ignored duplicate CMS event {EventType} for entity {EntityId}, version {Version}")]
    private static partial void LogDuplicateEvent(
        ILogger logger,
        CmsEventType eventType,
        string entityId,
        int? version);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Processed CMS event {EventType} for entity {EntityId}, version {Version}, outcome {Outcome}")]
    private static partial void LogProcessedEvent(
        ILogger logger,
        CmsEventType eventType,
        string entityId,
        int? version,
        CmsEventOutcome outcome);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Rejected CMS event {EventType} for entity {EntityId}, version {Version}: {Reason}")]
    private static partial void LogRejectedEvent(
        ILogger logger,
        CmsEventType eventType,
        string entityId,
        int? version,
        string reason);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "CMS event {EventType} for entity {EntityId} was processed concurrently")]
    private static partial void LogConcurrentEvent(
        ILogger logger,
        CmsEventType eventType,
        string entityId,
        Exception exception);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Failed CMS event {EventType} for entity {EntityId}, version {Version}")]
    private static partial void LogFailedEvent(
        ILogger logger,
        CmsEventType eventType,
        string entityId,
        int? version,
        Exception exception);
}
