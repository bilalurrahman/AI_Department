using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace Shortener.Tests;

public class LinksTests
{
    private static WebApplicationFactory<Program> Factory(bool enabled) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.ConfigureAppConfiguration((_, cfg) =>
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["FeatureFlags:LinkShortener"] = enabled ? "true" : "false",
                })));

    private static HttpClient NoRedirectClient(WebApplicationFactory<Program> f) =>
        f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    [Fact]
    public async Task Shorten_then_resolve_redirects_to_the_original_url()
    {
        using var client = NoRedirectClient(Factory(true));

        var create = await client.PostAsJsonAsync("/links", new { url = "https://example.com/page" });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        using var doc = JsonDocument.Parse(await create.Content.ReadAsStringAsync());
        var shortUrl = doc.RootElement.GetProperty("shortUrl").GetString()!;

        var resolve = await client.GetAsync(shortUrl);
        Assert.Equal(HttpStatusCode.Redirect, resolve.StatusCode);
        Assert.Equal("https://example.com/page", resolve.Headers.Location?.ToString());
    }

    [Fact]
    public async Task Unknown_code_is_not_found()
    {
        using var client = NoRedirectClient(Factory(true));
        var res = await client.GetAsync("/l/zzzz");
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [Fact]
    public async Task Invalid_url_is_rejected()
    {
        using var client = NoRedirectClient(Factory(true));
        var res = await client.PostAsJsonAsync("/links", new { url = "not-a-url" });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Shorten_is_404_when_flag_disabled()
    {
        using var client = NoRedirectClient(Factory(false));
        var res = await client.PostAsJsonAsync("/links", new { url = "https://example.com" });
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }
}
