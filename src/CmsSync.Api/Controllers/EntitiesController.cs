using System.Text.Json;
using CmsSync.Api.Authentication;
using CmsSync.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CmsSync.Api.Controllers;

[ApiController]
[Route("api/entities")]
[Authorize(Policy = AuthPolicies.ApiUser)]
public sealed class EntitiesController(
    CmsReadDbContext readContext,
    IDbContextFactory<CmsWriteDbContext> writeContextFactory,
    TimeProvider timeProvider) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<PagedResponse<ContentEntityResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<PagedResponse<ContentEntityResponse>>> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100)
        {
            return BadRequest(new { message = "Page must be positive and pageSize must be between 1 and 100." });
        }

        var isAdmin = User.IsInRole(AuthRoles.Admin);
        var query = VisibleEntities(isAdmin);
        var total = await query.CountAsync(cancellationToken);
        var records = await query
            .OrderBy(entity => entity.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(entity => new EntityProjection(
                entity.Id,
                entity.LatestPublishedVersion,
                entity.LatestObservedVersion,
                entity.LatestPublishedPayloadJson,
                entity.IsCmsPublished,
                entity.IsLocallyDisabled,
                entity.LastCmsStateChangedAt,
                entity.UpdatedAt))
            .ToListAsync(cancellationToken);

        return Ok(new PagedResponse<ContentEntityResponse>(
            records.Select(Map).ToArray(),
            page,
            pageSize,
            total));
    }

    [HttpGet("{id}")]
    [ProducesResponseType<ContentEntityResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ContentEntityResponse>> Get(
        string id,
        CancellationToken cancellationToken)
    {
        var record = await VisibleEntities(User.IsInRole(AuthRoles.Admin))
            .Where(entity => entity.Id == id)
            .Select(entity => new EntityProjection(
                entity.Id,
                entity.LatestPublishedVersion,
                entity.LatestObservedVersion,
                entity.LatestPublishedPayloadJson,
                entity.IsCmsPublished,
                entity.IsLocallyDisabled,
                entity.LastCmsStateChangedAt,
                entity.UpdatedAt))
            .SingleOrDefaultAsync(cancellationToken);

        return record is null ? NotFound() : Ok(Map(record));
    }

    [HttpPatch("{id}/local-visibility")]
    [Authorize(Policy = AuthPolicies.ApiAdmin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> SetLocalVisibility(
        string id,
        [FromBody] LocalVisibilityRequest request,
        CancellationToken cancellationToken)
    {
        await using var writeContext = await writeContextFactory.CreateDbContextAsync(cancellationToken);
        var entity = await writeContext.ContentEntities.FindAsync([id], cancellationToken);
        if (entity is null)
        {
            return NotFound();
        }

        entity.IsLocallyDisabled = request.Disabled;
        entity.UpdatedAt = timeProvider.GetUtcNow();
        await writeContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private IQueryable<CmsSync.Core.Entities.ContentEntity> VisibleEntities(bool isAdmin)
    {
        var query = readContext.ContentEntities.AsNoTracking();
        return isAdmin
            ? query
            : query.Where(entity => entity.IsCmsPublished && !entity.IsLocallyDisabled);
    }

    private static ContentEntityResponse Map(EntityProjection entity)
    {
        JsonElement? payload = entity.PayloadJson is null
            ? null
            : JsonSerializer.Deserialize<JsonElement>(entity.PayloadJson);

        return new ContentEntityResponse(
            entity.Id,
            entity.LatestPublishedVersion,
            entity.LatestObservedVersion,
            payload,
            entity.IsCmsPublished,
            entity.IsLocallyDisabled,
            entity.IsCmsPublished && !entity.IsLocallyDisabled,
            entity.LastCmsStateChangedAt,
            entity.UpdatedAt);
    }

    private sealed record EntityProjection(
        string Id,
        int? LatestPublishedVersion,
        int LatestObservedVersion,
        string? PayloadJson,
        bool IsCmsPublished,
        bool IsLocallyDisabled,
        DateTimeOffset LastCmsStateChangedAt,
        DateTimeOffset UpdatedAt);
}

public sealed record LocalVisibilityRequest(bool Disabled);

public sealed record ContentEntityResponse(
    string Id,
    int? LatestPublishedVersion,
    int LatestObservedVersion,
    JsonElement? Payload,
    bool IsCmsPublished,
    bool IsLocallyDisabled,
    bool IsEnabled,
    DateTimeOffset LastCmsStateChangedAt,
    DateTimeOffset UpdatedAt);

public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);
