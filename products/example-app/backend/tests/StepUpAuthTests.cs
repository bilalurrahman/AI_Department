using System.Net;
using System.Net.Http.Json;
using ExampleApp.Export;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace ExampleApp.Tests;

// Slice 5: step-up re-authentication. The token is issued only on valid credentials and expires.
public class StepUpAuthTests
{
    private static WebApplicationFactory<Program> Factory(FakeClock? clock = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.ConfigureAppConfiguration((_, cfg) =>
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["FeatureFlags:SelfServeExport"] = "true",
                }));
            if (clock is not null)
                b.ConfigureServices(s => s.AddSingleton<IClock>(clock)); // last registration wins
        });

    [Fact]
    public async Task StepUp_with_wrong_password_is_unauthorized()
    {
        using var client = Factory().CreateClient();
        var res = await client.PostAsJsonAsync("/auth/step-up", new { userId = "user-a", password = "wrong" });
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task StepUp_token_expires_after_the_window()
    {
        var clock = new FakeClock();
        using var factory = Factory(clock);
        using var client = factory.CreateClient();

        var token = await TestAuth.StepUpAsync(client, "user-a", "pw-a");

        // Within the window the token works.
        var ok = await client.SendAsync(TestAuth.WithStepUp(HttpMethod.Get, "/export", token));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);

        // After 6 minutes (TTL is 5) it no longer does.
        clock.UtcNow = clock.UtcNow.AddMinutes(6);
        var expired = await client.SendAsync(TestAuth.WithStepUp(HttpMethod.Get, "/export", token));
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
    }
}
