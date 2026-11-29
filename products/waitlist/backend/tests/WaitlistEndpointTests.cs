using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace Waitlist.Tests;

public class WaitlistEndpointTests
{
    private const string OwnerKey = "test-owner-key-123";

    private static WebApplicationFactory<Program> Factory(bool enabled) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.ConfigureAppConfiguration((_, cfg) =>
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["FeatureFlags:Waitlist"] = enabled ? "true" : "false",
                    ["Waitlist:StatsApiKey"] = OwnerKey,
                })));

    private static Task<HttpResponseMessage> GetStatsAsync(HttpClient client)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, "/waitlist/stats");
        req.Headers.Add("X-Api-Key", OwnerKey);
        return client.SendAsync(req);
    }

    private static async Task<JsonElement> JoinAsync(HttpClient client, string email, string? referral = null)
    {
        var res = await client.PostAsJsonAsync("/waitlist", new { email, @ref = referral });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement;
    }

    [Fact]
    public async Task First_join_gets_position_1_and_a_code()
    {
        using var client = Factory(true).CreateClient();
        var body = await JoinAsync(client, "a@example.com");
        Assert.Equal(1, body.GetProperty("position").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("referralCode").GetString()));
    }

    [Fact]
    public async Task Second_distinct_email_gets_position_2()
    {
        using var client = Factory(true).CreateClient();
        await JoinAsync(client, "a@example.com");
        var second = await JoinAsync(client, "b@example.com");
        Assert.Equal(2, second.GetProperty("position").GetInt32());
    }

    [Fact]
    public async Task Rejoining_same_email_is_idempotent()
    {
        using var client = Factory(true).CreateClient();
        var first = await JoinAsync(client, "a@example.com");
        var again = await JoinAsync(client, "A@Example.com"); // case-insensitive

        Assert.Equal(first.GetProperty("position").GetInt32(), again.GetProperty("position").GetInt32());
        Assert.Equal(first.GetProperty("referralCode").GetString(), again.GetProperty("referralCode").GetString());

        var stats = await GetStatsAsync(client);
        using var doc = JsonDocument.Parse(await stats.Content.ReadAsStringAsync());
        Assert.Equal(1, doc.RootElement.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Invalid_email_is_rejected_and_not_counted()
    {
        using var client = Factory(true).CreateClient();
        var res = await client.PostAsJsonAsync("/waitlist", new { email = "not-an-email" });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);

        var stats = await GetStatsAsync(client);
        using var doc = JsonDocument.Parse(await stats.Content.ReadAsStringAsync());
        Assert.Equal(0, doc.RootElement.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Status_by_code_returns_position_and_hides_pii()
    {
        using var client = Factory(true).CreateClient();
        var join = await JoinAsync(client, "a@example.com");
        var code = join.GetProperty("referralCode").GetString()!;

        var res = await client.GetAsync($"/waitlist/{code}");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var raw = await res.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(raw);
        Assert.Equal(1, doc.RootElement.GetProperty("position").GetInt32());
        Assert.DoesNotContain("a@example.com", raw); // no PII exposed via an enumerable code
    }

    [Fact]
    public async Task Unknown_code_is_not_found()
    {
        using var client = Factory(true).CreateClient();
        var res = await client.GetAsync("/waitlist/w-nope");
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [Fact]
    public async Task Joining_with_a_referral_increments_the_referrer()
    {
        using var client = Factory(true).CreateClient();
        var a = await JoinAsync(client, "a@example.com");
        var codeA = a.GetProperty("referralCode").GetString()!;

        await JoinAsync(client, "b@example.com", referral: codeA);

        var status = await client.GetAsync($"/waitlist/{codeA}");
        using var doc = JsonDocument.Parse(await status.Content.ReadAsStringAsync());
        Assert.Equal(1, doc.RootElement.GetProperty("referrals").GetInt32());
    }

    [Fact]
    public async Task Everything_is_404_when_the_flag_is_off()
    {
        using var client = Factory(false).CreateClient();
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.PostAsJsonAsync("/waitlist", new { email = "a@example.com" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/waitlist/w-1")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/waitlist/stats")).StatusCode);
    }

    [Fact]
    public async Task Stats_requires_the_owner_key()
    {
        using var client = Factory(true).CreateClient();

        // No credential.
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/waitlist/stats")).StatusCode);

        // Wrong credential.
        var wrong = new HttpRequestMessage(HttpMethod.Get, "/waitlist/stats");
        wrong.Headers.Add("X-Api-Key", "not-the-key");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(wrong)).StatusCode);

        // Correct credential.
        Assert.Equal(HttpStatusCode.OK, (await GetStatsAsync(client)).StatusCode);
    }

    [Fact]
    public async Task Stats_accepts_the_bearer_scheme()
    {
        using var client = Factory(true).CreateClient();
        var req = new HttpRequestMessage(HttpMethod.Get, "/waitlist/stats");
        req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", OwnerKey);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(req)).StatusCode);
    }

    [Fact]
    public async Task Stats_is_hidden_when_no_key_is_configured()
    {
        // Flag on but no StatsApiKey set -> fail closed -> 404, even with a credential.
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.ConfigureAppConfiguration((_, cfg) =>
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["FeatureFlags:Waitlist"] = "true",
                    ["Waitlist:StatsApiKey"] = "", // explicit: not configured
                })));
        using var client = factory.CreateClient();
        var req = new HttpRequestMessage(HttpMethod.Get, "/waitlist/stats");
        req.Headers.Add("X-Api-Key", "anything");
        Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(req)).StatusCode);
    }
}
