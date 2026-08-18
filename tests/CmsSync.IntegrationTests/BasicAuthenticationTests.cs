using System.Net;

namespace CmsSync.IntegrationTests;

[Collection(IntegrationTestGroup.Name)]
public sealed class BasicAuthenticationTests(CmsSyncWebApplicationFactory factory)
{
    [Fact]
    public async Task CmsEndpoint_WithValidCmsCredentials_ReturnsSuccess()
    {
        using var client = factory.CreateClient(
            CmsSyncWebApplicationFactory.CmsUsername,
            CmsSyncWebApplicationFactory.CmsPassword);

        using var response = await client.PostCmsEventsAsync(DeleteEvent("auth-valid"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(CmsSyncWebApplicationFactory.CmsUsername, "wrong-password")]
    [InlineData(CmsSyncWebApplicationFactory.UserUsername, CmsSyncWebApplicationFactory.UserPassword)]
    public async Task CmsEndpoint_WithInvalidOrConsumerCredentials_ReturnsUnauthorized(
        string? username,
        string? password)
    {
        using var client = factory.CreateClient(username, password);

        using var response = await client.PostCmsEventsAsync(DeleteEvent(Guid.NewGuid().ToString("N")));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("Basic", response.Headers.WwwAuthenticate.Single().Scheme, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConsumerEndpoint_WithValidUserCredentials_ReturnsSuccess()
    {
        using var client = factory.CreateClient(
            CmsSyncWebApplicationFactory.UserUsername,
            CmsSyncWebApplicationFactory.UserPassword);

        using var response = await client.GetAsync("/api/entities");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ConsumerEndpoint_WithCmsCredentials_ReturnsUnauthorized()
    {
        using var client = factory.CreateClient(
            CmsSyncWebApplicationFactory.CmsUsername,
            CmsSyncWebApplicationFactory.CmsPassword);

        using var response = await client.GetAsync("/api/entities");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static object DeleteEvent(string id) => new
    {
        type = "delete",
        id,
        timestamp = "2026-01-01T00:00:00Z"
    };
}
