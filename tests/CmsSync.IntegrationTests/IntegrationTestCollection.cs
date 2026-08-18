namespace CmsSync.IntegrationTests;

[CollectionDefinition(Name)]
public sealed class IntegrationTestGroup : ICollectionFixture<CmsSyncWebApplicationFactory>
{
    public const string Name = "CMS Sync integration tests";
}
