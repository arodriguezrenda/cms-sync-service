using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace CmsSync.IntegrationTests;

public sealed class CmsSyncWebApplicationFactory : WebApplicationFactory<Program>
{
    public const string CmsUsername = "test-cms-user";
    public const string CmsPassword = "0ec5ff7d-d0cc-4bf8-91f4-0d0a53c3322f";
    public const string UserUsername = "test-api-user";
    public const string UserPassword = "1fc0130f-d479-488e-8543-e0e8bf2e351e";
    public const string AdminUsername = "test-api-admin";
    public const string AdminPassword = "2dbe8a75-923a-47f2-9a4b-b0e1df9a7375";

    private readonly string databasePath;
    private readonly string hostingEnvironment;
    private readonly IReadOnlyDictionary<string, string> environmentSettings;

    public CmsSyncWebApplicationFactory()
        : this("Testing")
    {
    }

    internal CmsSyncWebApplicationFactory(string hostingEnvironment)
    {
        this.hostingEnvironment = hostingEnvironment;
        databasePath = Path.Combine(Path.GetTempPath(), $"cms-sync-tests-{Guid.NewGuid():N}.db");
        environmentSettings = new Dictionary<string, string>
        {
            ["ConnectionStrings__CmsDatabase"] = $"Data Source={databasePath};Default Timeout=30",
            ["Database__ApplyMigrationsOnStartup"] = "true",
            ["Authentication__Cms__Username"] = CmsUsername,
            ["Authentication__Cms__Password"] = CmsPassword,
            ["Authentication__ApiUsers__0__Username"] = UserUsername,
            ["Authentication__ApiUsers__0__Password"] = UserPassword,
            ["Authentication__ApiUsers__0__Role"] = "User",
            ["Authentication__ApiUsers__1__Username"] = AdminUsername,
            ["Authentication__ApiUsers__1__Password"] = AdminPassword,
            ["Authentication__ApiUsers__1__Role"] = "Admin"
        };

        foreach (var setting in environmentSettings)
        {
            Environment.SetEnvironmentVariable(setting.Key, setting.Value);
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(hostingEnvironment);
        builder.ConfigureLogging(logging => logging.ClearProviders());
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
        {
            foreach (var setting in environmentSettings)
            {
                Environment.SetEnvironmentVariable(setting.Key, null);
            }

            SqliteConnection.ClearAllPools();
            DeleteIfExists(databasePath);
            DeleteIfExists($"{databasePath}-shm");
            DeleteIfExists($"{databasePath}-wal");
        }
    }

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}
