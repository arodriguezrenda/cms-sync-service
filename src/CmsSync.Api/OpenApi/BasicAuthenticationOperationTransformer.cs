using CmsSync.Api.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace CmsSync.Api.OpenApi;

public sealed class BasicAuthenticationOperationTransformer : IOpenApiOperationTransformer
{
    public Task TransformAsync(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken)
    {
        var policies = context.Description.ActionDescriptor.EndpointMetadata
            .OfType<IAuthorizeData>()
            .Select(metadata => metadata.Policy)
            .Where(policy => policy is not null)
            .ToHashSet(StringComparer.Ordinal);

        var scheme = policies.Contains(AuthPolicies.CmsWriter)
            ? AuthSchemes.Cms
            : policies.Contains(AuthPolicies.ApiUser) || policies.Contains(AuthPolicies.ApiAdmin)
                ? AuthSchemes.Api
                : null;

        if (scheme is null)
        {
            return Task.CompletedTask;
        }

        operation.Security =
        [
            new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference(scheme, context.Document, null)] = []
            }
        ];

        return Task.CompletedTask;
    }
}
