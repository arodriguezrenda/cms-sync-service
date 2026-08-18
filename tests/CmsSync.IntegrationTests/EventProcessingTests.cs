using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CmsSync.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CmsSync.IntegrationTests;

[Collection(IntegrationTestGroup.Name)]
public sealed class EventProcessingTests(CmsSyncWebApplicationFactory factory)
{
    [Fact]
    public async Task PublishVersionOneCreatesEntity_AndVersionTwoUpdatesPublishedSnapshot()
    {
        const string entityId = "add-update-flow";
        using var cmsClient = CreateCmsClient();

        using var createResponse = await cmsClient.PostCmsEventsAsync(
            PublishEvent(entityId, 1, "created", "2026-01-01T00:00:00Z"));
        createResponse.EnsureSuccessStatusCode();

        using var updateResponse = await cmsClient.PostCmsEventsAsync(
            PublishEvent(entityId, 2, "updated", "2026-01-02T00:00:00Z"));
        updateResponse.EnsureSuccessStatusCode();

        using var userClient = CreateUserClient();
        var entity = await userClient.GetFromJsonAsync<JsonElement>($"/api/entities/{entityId}");
        Assert.Equal(2, entity.GetProperty("latestPublishedVersion").GetInt32());
        Assert.Equal(2, entity.GetProperty("latestObservedVersion").GetInt32());
        Assert.Equal("updated", entity.GetProperty("payload").GetProperty("title").GetString());

        await using var context = await CreateWriteContextAsync();
        Assert.Equal(2, await context.ContentRevisions.CountAsync(revision => revision.EntityId == entityId));
    }

    [Fact]
    public async Task UnpublishOfNeverPublishedRevision_PreservesLastPublishedDataAndDisablesEntity()
    {
        const string entityId = "unpublish-corner-case";
        using var cmsClient = CreateCmsClient();

        using var ingestionResponse = await cmsClient.PostCmsEventsAsync(
            PublishEvent(entityId, 1, "published-v1", "2026-01-01T00:00:00Z"),
            PublishEvent(entityId, 2, "published-v2", "2026-01-02T00:00:00Z"),
            UnpublishEvent(entityId, 3, "draft-v3", "2026-01-03T00:00:00Z"));
        ingestionResponse.EnsureSuccessStatusCode();

        using var userClient = CreateUserClient();
        using var userResponse = await userClient.GetAsync($"/api/entities/{entityId}");
        Assert.Equal(HttpStatusCode.NotFound, userResponse.StatusCode);

        using var adminClient = CreateAdminClient();
        using var adminResponse = await adminClient.GetAsync($"/api/entities/{entityId}");
        adminResponse.EnsureSuccessStatusCode();
        var entity = await adminResponse.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(2, entity.GetProperty("latestPublishedVersion").GetInt32());
        Assert.Equal(3, entity.GetProperty("latestObservedVersion").GetInt32());
        Assert.Equal("published-v2", entity.GetProperty("payload").GetProperty("title").GetString());
        Assert.False(entity.GetProperty("isCmsPublished").GetBoolean());
        Assert.False(entity.GetProperty("isEnabled").GetBoolean());

        await using var context = await CreateWriteContextAsync();
        var revision = await context.ContentRevisions.AsNoTracking()
            .SingleAsync(item => item.EntityId == entityId && item.Version == 3);
        Assert.False(revision.WasPublished);
        Assert.NotNull(revision.UnpublishedAt);
        Assert.Contains("draft-v3", revision.PayloadJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Delete_HardDeletesEntityAndRevisionData()
    {
        const string entityId = "hard-delete";
        using var cmsClient = CreateCmsClient();

        using var publishResponse = await cmsClient.PostCmsEventsAsync(
            PublishEvent(entityId, 1, "to-delete", "2026-02-01T00:00:00Z"));
        publishResponse.EnsureSuccessStatusCode();

        using var deleteResponse = await cmsClient.PostCmsEventsAsync(
            DeleteEvent(entityId, "2026-02-02T00:00:00Z"));
        deleteResponse.EnsureSuccessStatusCode();

        using var adminClient = CreateAdminClient();
        using var getResponse = await adminClient.GetAsync($"/api/entities/{entityId}");
        Assert.Equal(HttpStatusCode.NotFound, getResponse.StatusCode);

        await using var context = await CreateWriteContextAsync();
        Assert.False(await context.ContentEntities.AnyAsync(entity => entity.Id == entityId));
        Assert.False(await context.ContentRevisions.AnyAsync(revision => revision.EntityId == entityId));
    }

    [Fact]
    public async Task DuplicateEvent_IsProcessedOnlyOnce()
    {
        const string entityId = "duplicate-event";
        var cmsEvent = PublishEvent(entityId, 1, "same-payload", "2026-03-01T00:00:00Z");
        using var cmsClient = CreateCmsClient();

        using var firstResponse = await cmsClient.PostCmsEventsAsync(cmsEvent);
        firstResponse.EnsureSuccessStatusCode();
        using var secondResponse = await cmsClient.PostCmsEventsAsync(cmsEvent);
        secondResponse.EnsureSuccessStatusCode();
        var result = await secondResponse.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(1, result.GetProperty("duplicates").GetInt32());

        await using var context = await CreateWriteContextAsync();
        Assert.Equal(1, await context.CmsEventRecords.CountAsync(record => record.EntityId == entityId));
        Assert.Equal(1, await context.ContentRevisions.CountAsync(revision => revision.EntityId == entityId));
    }

    [Fact]
    public async Task SameVersionWithDifferentPayload_IsRejectedAndPreservesOriginalRevision()
    {
        const string entityId = "immutable-version";
        using var cmsClient = CreateCmsClient();

        using var firstResponse = await cmsClient.PostCmsEventsAsync(
            PublishEvent(entityId, 1, "original", "2026-03-03T00:00:00Z"));
        firstResponse.EnsureSuccessStatusCode();

        using var conflictResponse = await cmsClient.PostCmsEventsAsync(
            PublishEvent(entityId, 1, "conflicting", "2026-03-04T00:00:00Z"));
        conflictResponse.EnsureSuccessStatusCode();
        var result = await conflictResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, result.GetProperty("failed").GetInt32());

        using var userClient = CreateUserClient();
        var entity = await userClient.GetFromJsonAsync<JsonElement>($"/api/entities/{entityId}");
        Assert.Equal("original", entity.GetProperty("payload").GetProperty("title").GetString());

        await using var context = await CreateWriteContextAsync();
        Assert.Equal(1, await context.ContentRevisions.CountAsync(revision => revision.EntityId == entityId));
    }

    [Fact]
    public async Task SemanticallyIdenticalPayloadsWithDifferentPropertyOrder_AreDuplicates()
    {
        const string entityId = "canonical-payload";
        using var cmsClient = CreateCmsClient();

        using var firstResponse = await cmsClient.PostCmsEventsAsync(new
        {
            type = "publish",
            id = entityId,
            payload = new Dictionary<string, object> { ["title"] = "same", ["priority"] = 1 },
            version = 1,
            timestamp = "2026-03-02T00:00:00Z"
        });
        firstResponse.EnsureSuccessStatusCode();

        using var secondResponse = await cmsClient.PostCmsEventsAsync(new
        {
            type = "publish",
            id = entityId,
            payload = new Dictionary<string, object> { ["priority"] = 1, ["title"] = "same" },
            version = 1,
            timestamp = "2026-03-02T00:00:00Z"
        });
        secondResponse.EnsureSuccessStatusCode();
        var result = await secondResponse.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(1, result.GetProperty("duplicates").GetInt32());
    }

    [Fact]
    public async Task OlderPublish_DoesNotReplaceLatestPublishedVersion()
    {
        const string entityId = "out-of-order";
        using var cmsClient = CreateCmsClient();

        using var response = await cmsClient.PostCmsEventsAsync(
            PublishEvent(entityId, 2, "newer", "2026-04-02T00:00:00Z"),
            PublishEvent(entityId, 1, "older", "2026-04-01T00:00:00Z"));
        response.EnsureSuccessStatusCode();

        using var userClient = CreateUserClient();
        var entity = await userClient.GetFromJsonAsync<JsonElement>($"/api/entities/{entityId}");
        Assert.Equal(2, entity.GetProperty("latestPublishedVersion").GetInt32());
        Assert.Equal("newer", entity.GetProperty("payload").GetProperty("title").GetString());
    }

    [Fact]
    public async Task PublishOlderThanDelete_IsIgnoredAndDoesNotResurrectEntity()
    {
        const string entityId = "delete-tombstone";
        using var cmsClient = CreateCmsClient();

        using var initialResponse = await cmsClient.PostCmsEventsAsync(
            PublishEvent(entityId, 1, "initial", "2026-05-01T00:00:00Z"),
            DeleteEvent(entityId, "2026-05-03T00:00:00Z"));
        initialResponse.EnsureSuccessStatusCode();

        using var staleResponse = await cmsClient.PostCmsEventsAsync(
            PublishEvent(entityId, 2, "stale", "2026-05-02T00:00:00Z"));
        staleResponse.EnsureSuccessStatusCode();
        var result = await staleResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, result.GetProperty("ignored").GetInt32());

        using var adminClient = CreateAdminClient();
        using var getResponse = await adminClient.GetAsync($"/api/entities/{entityId}");
        Assert.Equal(HttpStatusCode.NotFound, getResponse.StatusCode);
    }

    [Fact]
    public async Task AdminLocalDisable_HidesEntityFromUserWithoutChangingCmsState()
    {
        const string entityId = "local-disable";
        using var cmsClient = CreateCmsClient();
        using var publishResponse = await cmsClient.PostCmsEventsAsync(
            PublishEvent(entityId, 1, "visible", "2026-06-01T00:00:00Z"));
        publishResponse.EnsureSuccessStatusCode();

        using var userClient = CreateUserClient();
        using var forbiddenResponse = await userClient.PatchAsJsonAsync(
            $"/api/entities/{entityId}/local-visibility",
            new { disabled = true });
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResponse.StatusCode);

        using var adminClient = CreateAdminClient();
        using var disableResponse = await adminClient.PatchAsJsonAsync(
            $"/api/entities/{entityId}/local-visibility",
            new { disabled = true });
        Assert.Equal(HttpStatusCode.NoContent, disableResponse.StatusCode);

        using var hiddenResponse = await userClient.GetAsync($"/api/entities/{entityId}");
        Assert.Equal(HttpStatusCode.NotFound, hiddenResponse.StatusCode);

        var entity = await adminClient.GetFromJsonAsync<JsonElement>($"/api/entities/{entityId}");
        Assert.True(entity.GetProperty("isCmsPublished").GetBoolean());
        Assert.True(entity.GetProperty("isLocallyDisabled").GetBoolean());
        Assert.False(entity.GetProperty("isEnabled").GetBoolean());
    }

    [Fact]
    public async Task InvalidPublish_IsRejectedBeforePersistence()
    {
        const string entityId = "invalid-publish";
        using var cmsClient = CreateCmsClient();

        using var response = await cmsClient.PostCmsEventsAsync(new
        {
            type = "publish",
            id = entityId,
            version = 1,
            timestamp = "2026-07-01T00:00:00Z"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await using var context = await CreateWriteContextAsync();
        Assert.False(await context.ContentEntities.AnyAsync(entity => entity.Id == entityId));
    }

    [Fact]
    public async Task BatchLargerThanMaximum_IsRejectedBeforePersistence()
    {
        using var cmsClient = CreateCmsClient();
        var events = Enumerable.Range(1, 101)
            .Select(version => PublishEvent(
                "oversized-batch",
                version,
                $"version-{version}",
                $"2026-08-01T00:{version % 60:00}:00Z"))
            .ToArray();

        using var response = await cmsClient.PostAsJsonAsync("/cms/events", events);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await using var context = await CreateWriteContextAsync();
        Assert.False(await context.ContentEntities.AnyAsync(entity => entity.Id == "oversized-batch"));
    }

    private HttpClient CreateCmsClient() => factory.CreateClient(
        CmsSyncWebApplicationFactory.CmsUsername,
        CmsSyncWebApplicationFactory.CmsPassword);

    private HttpClient CreateUserClient() => factory.CreateClient(
        CmsSyncWebApplicationFactory.UserUsername,
        CmsSyncWebApplicationFactory.UserPassword);

    private HttpClient CreateAdminClient() => factory.CreateClient(
        CmsSyncWebApplicationFactory.AdminUsername,
        CmsSyncWebApplicationFactory.AdminPassword);

    private async Task<CmsWriteDbContext> CreateWriteContextAsync()
    {
        var contextFactory = factory.Services.GetRequiredService<IDbContextFactory<CmsWriteDbContext>>();
        return await contextFactory.CreateDbContextAsync();
    }

    private static object PublishEvent(string id, int version, string title, string timestamp) => new
    {
        type = "publish",
        id,
        payload = new { title },
        version,
        timestamp
    };

    private static object UnpublishEvent(string id, int version, string title, string timestamp) => new
    {
        type = "unPublish",
        id,
        payload = new { title },
        version,
        timestamp
    };

    private static object DeleteEvent(string id, string timestamp) => new
    {
        type = "delete",
        id,
        timestamp
    };
}
