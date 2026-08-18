using System.Net;
using System.Text.Json;

namespace CmsSync.IntegrationTests;

[Collection(IntegrationTestGroup.Name)]
public sealed class OpenApiTests
{
    [Fact]
    public async Task DevelopmentDocumentation_ExposesScalarAndExpectedAuthenticationSchemes()
    {
        using var factory = new CmsSyncWebApplicationFactory("Development");
        using var client = factory.CreateClient();

        using var scalarResponse = await client.GetAsync("/scalar");
        Assert.Equal(HttpStatusCode.OK, scalarResponse.StatusCode);
        Assert.Equal("text/html", scalarResponse.Content.Headers.ContentType?.MediaType);

        using var documentResponse = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, documentResponse.StatusCode);

        await using var stream = await documentResponse.Content.ReadAsStreamAsync();
        using var document = await JsonDocument.ParseAsync(stream);
        var root = document.RootElement;

        var schemes = root.GetProperty("components").GetProperty("securitySchemes");
        AssertBasicScheme(schemes.GetProperty("CmsBasic"));
        AssertBasicScheme(schemes.GetProperty("ApiBasic"));

        var paths = root.GetProperty("paths");
        AssertSecurityScheme(paths.GetProperty("/cms/events").GetProperty("post"), "CmsBasic");
        AssertSecurityScheme(paths.GetProperty("/api/entities").GetProperty("get"), "ApiBasic");
        AssertSecurityScheme(
            paths.GetProperty("/api/entities/{id}/local-visibility").GetProperty("patch"),
            "ApiBasic");
    }

    private static void AssertBasicScheme(JsonElement scheme)
    {
        Assert.Equal("http", scheme.GetProperty("type").GetString());
        Assert.Equal("basic", scheme.GetProperty("scheme").GetString());
    }

    private static void AssertSecurityScheme(JsonElement operation, string expectedScheme)
    {
        var requirement = operation.GetProperty("security")[0];
        Assert.True(requirement.TryGetProperty(expectedScheme, out _));
    }
}
