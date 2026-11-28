using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace ExampleApp.Tests;

// Slices 3 & 5: GET /export?format=csv returns the token owner's records as text/csv.
public class ExportEndpointCsvTests
{
    private static WebApplicationFactory<Program> EnabledFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.ConfigureAppConfiguration((_, cfg) =>
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["FeatureFlags:SelfServeExport"] = "true",
                })));

    [Fact]
    public async Task Export_csv_returns_text_csv_with_only_the_token_owners_rows()
    {
        using var client = EnabledFactory().CreateClient();
        var token = await TestAuth.StepUpAsync(client, "user-a", "pw-a");
        var res = await client.SendAsync(TestAuth.WithStepUp(HttpMethod.Get, "/export?format=csv", token));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("text/csv", res.Content.Headers.ContentType?.MediaType);

        var body = await res.Content.ReadAsStringAsync();
        Assert.StartsWith("Id,OwnerUserId,Name", body);
        Assert.Contains("A's first", body);
        Assert.Contains("A's second", body);
        Assert.DoesNotContain("secret", body);
    }

    [Fact]
    public async Task Export_defaults_to_json_when_no_format()
    {
        using var client = EnabledFactory().CreateClient();
        var token = await TestAuth.StepUpAsync(client, "user-a", "pw-a");
        var res = await client.SendAsync(TestAuth.WithStepUp(HttpMethod.Get, "/export", token));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("application/json", res.Content.Headers.ContentType?.MediaType);
    }
}
