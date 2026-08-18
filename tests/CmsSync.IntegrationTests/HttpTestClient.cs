using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;

namespace CmsSync.IntegrationTests;

internal static class HttpTestClient
{
    public static HttpClient CreateClient(
        this CmsSyncWebApplicationFactory factory,
        string? username = null,
        string? password = null)
    {
        var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

        if (username is not null && password is not null)
        {
            var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}"));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", encoded);
        }

        return client;
    }

    public static Task<HttpResponseMessage> PostCmsEventsAsync(
        this HttpClient client,
        params object[] events)
    {
        return client.PostAsJsonAsync("/cms/events", events);
    }
}
