using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace CmsSync.Api.OpenApi;

public sealed class BasicAuthenticationDocumentTransformer : IOpenApiDocumentTransformer
{
    public Task TransformAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken)
    {
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[Authentication.AuthSchemes.Cms] = CreateScheme(
            "CMS webhook credentials",
            "Used only by the CMS organization to submit event batches.");
        document.Components.SecuritySchemes[Authentication.AuthSchemes.Api] = CreateScheme(
            "Consumer or admin credentials",
            "Used by authenticated consumers and administrators to access entity endpoints.");

        return Task.CompletedTask;
    }

    private static OpenApiSecurityScheme CreateScheme(string name, string description) => new()
    {
        Type = SecuritySchemeType.Http,
        Scheme = "basic",
        Name = name,
        Description = description
    };
}
