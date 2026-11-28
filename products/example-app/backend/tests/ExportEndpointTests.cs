using System.Net;
using System.Text.Json;
using ExampleApp.Export;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace ExampleApp.Tests;

// Slice 2: GET /export is behind the SelfServeExport feature flag and returns only the caller's records.
public class ExportEndpointTests
{
    private static WebApplicationFactory<Program> Factory(bool flagEnabled) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.ConfigureAppConfiguration((_, cfg) =>
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["FeatureFlags:SelfServeExport"] = flagEnabled ? "true" : "false",
                })));

    [Fact]
    public async Task Export_returns_404_when_flag_disabled()
    {
        using var client = Factory(false).CreateClient();
        var req = new HttpRequestMessage(HttpMethod.Get, "/export");
        req.Headers.Add("X-User-Id", "user-a");
        var res = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [Fact]
    public async Task Export_returns_401_when_no_user_header()
    {
        using var client = Factory(true).CreateClient();
        var res = await client.GetAsync("/export");
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Export_returns_only_callers_records_when_flag_enabled()
    {
        using var client = Factory(true).CreateClient();
        var req = new HttpRequestMessage(HttpMethod.Get, "/export");
        req.Headers.Add("X-User-Id", "user-a");
        var res = await client.SendAsync(req);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var items = JsonSerializer.Deserialize<UserRecord[]>(await res.Content.ReadAsStringAsync())!;
        Assert.Equal(2, items.Length);
        Assert.All(items, r => Assert.Equal("user-a", r.OwnerUserId));
    }
}
