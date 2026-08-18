namespace CmsSync.Api.Authentication;

public static class AuthSchemes
{
    public const string Cms = "CmsBasic";
    public const string Api = "ApiBasic";
}

public static class AuthPolicies
{
    public const string CmsWriter = "CmsWriter";
    public const string ApiUser = "ApiUser";
    public const string ApiAdmin = "ApiAdmin";
}

public static class AuthRoles
{
    public const string Cms = "Cms";
    public const string User = "User";
    public const string Admin = "Admin";
}
