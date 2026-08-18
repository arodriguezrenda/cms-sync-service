using Microsoft.AspNetCore.Authentication;

namespace CmsSync.Api.Authentication;

public sealed class BasicAuthenticationOptions : AuthenticationSchemeOptions
{
    public string Realm { get; set; } = "CmsSync";

    public IReadOnlyList<BasicCredential> Credentials { get; set; } = [];
}

public sealed record BasicCredential(string Username, string Password, string Role);

public sealed class CmsCredentialConfiguration
{
    public string Username { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;
}

public sealed class ApiCredentialConfiguration
{
    public string Username { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public string Role { get; set; } = string.Empty;
}
