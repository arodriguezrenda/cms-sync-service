using Microsoft.AspNetCore.Authentication;

namespace CmsSync.Api.Authentication;

public static class BasicAuthenticationRegistration
{
    public static IServiceCollection AddCmsBasicAuthentication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var cmsConfiguration = configuration.GetSection("Authentication:Cms")
            .Get<CmsCredentialConfiguration>()
            ?? throw new InvalidOperationException("CMS authentication configuration is required.");
        var apiConfigurations = configuration.GetSection("Authentication:ApiUsers")
            .Get<List<ApiCredentialConfiguration>>()
            ?? [];

        Validate(cmsConfiguration, apiConfigurations);

        services.AddAuthentication()
            .AddScheme<BasicAuthenticationOptions, BasicAuthenticationHandler>(
                AuthSchemes.Cms,
                options =>
                {
                    options.Realm = "CmsSync CMS webhook";
                    options.Credentials =
                    [
                        new BasicCredential(
                            cmsConfiguration.Username,
                            cmsConfiguration.Password,
                            AuthRoles.Cms)
                    ];
                })
            .AddScheme<BasicAuthenticationOptions, BasicAuthenticationHandler>(
                AuthSchemes.Api,
                options =>
                {
                    options.Realm = "CmsSync consumer API";
                    options.Credentials = apiConfigurations
                        .Select(user => new BasicCredential(user.Username, user.Password, user.Role))
                        .ToArray();
                });

        services.AddAuthorizationBuilder()
            .AddPolicy(AuthPolicies.CmsWriter, policy =>
            {
                policy.AddAuthenticationSchemes(AuthSchemes.Cms);
                policy.RequireRole(AuthRoles.Cms);
            })
            .AddPolicy(AuthPolicies.ApiUser, policy =>
            {
                policy.AddAuthenticationSchemes(AuthSchemes.Api);
                policy.RequireRole(AuthRoles.User, AuthRoles.Admin);
            })
            .AddPolicy(AuthPolicies.ApiAdmin, policy =>
            {
                policy.AddAuthenticationSchemes(AuthSchemes.Api);
                policy.RequireRole(AuthRoles.Admin);
            });

        return services;
    }

    private static void Validate(
        CmsCredentialConfiguration cmsConfiguration,
        List<ApiCredentialConfiguration> apiConfigurations)
    {
        if (cmsConfiguration.Username.Length is < 10 or > 20)
        {
            throw new InvalidOperationException("The CMS username must contain 10 to 20 characters.");
        }

        if (!Guid.TryParse(cmsConfiguration.Password, out _))
        {
            throw new InvalidOperationException("The CMS password must be a GUID.");
        }

        if (apiConfigurations.Count == 0)
        {
            throw new InvalidOperationException("At least one API user must be configured.");
        }

        if (!apiConfigurations.Any(user => string.Equals(user.Role, AuthRoles.Admin, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("At least one API admin must be configured.");
        }

        if (apiConfigurations.Any(user =>
                string.IsNullOrWhiteSpace(user.Username) ||
                string.IsNullOrWhiteSpace(user.Password) ||
                user.Role is not (AuthRoles.User or AuthRoles.Admin)))
        {
            throw new InvalidOperationException("Every API user requires a username, password, and valid role.");
        }

        if (apiConfigurations.Any(user =>
                string.Equals(user.Username, cmsConfiguration.Username, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("CMS and consumer API users must be different.");
        }

        if (apiConfigurations.Select(user => user.Username).Distinct(StringComparer.Ordinal).Count() !=
            apiConfigurations.Count)
        {
            throw new InvalidOperationException("API usernames must be unique.");
        }
    }
}
