using System.Net;
using System.Text.Json;
using ExampleApp.Export;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace ExampleApp.Tests;

// Slices 2 & 5: GET /export is behind the SelfServeExport flag and requires a step-up token;
// the caller identity comes from the token, and it returns only that user's records.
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
        var token = await TestAuth.StepUpAsync(client, "user-a", "pw-a");
        var res = await client.SendAsync(TestAuth.WithStepUp(HttpMethod.Get, "/export", token));
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [Fact]
    public async Task Export_returns_401_without_a_step_up_token()
    {
        using var client = Factory(true).CreateClient();
        var res = await client.GetAsync("/export");
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Export_returns_401_with_an_invalid_token()
    {
        using var client = Factory(true).CreateClient();
        var res = await client.SendAsync(TestAuth.WithStepUp(HttpMethod.Get, "/export", "not-a-real-token"));
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Export_returns_only_the_token_owners_records()
    {
        using var client = Factory(true).CreateClient();
        var token = await TestAuth.StepUpAsync(client, "user-a", "pw-a");
        var res = await client.SendAsync(TestAuth.WithStepUp(HttpMethod.Get, "/export", token));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var items = JsonSerializer.Deserialize<UserRecord[]>(await res.Content.ReadAsStringAsync())!;
        Assert.Equal(2, items.Length);
        Assert.All(items, r => Assert.Equal("user-a", r.OwnerUserId));
    }
}
