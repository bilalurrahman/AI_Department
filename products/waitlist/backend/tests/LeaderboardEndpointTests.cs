using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Waitlist.Tests;

/// <summary>
/// End-to-end leaderboard behaviour via the owner-authenticated <c>GET /waitlist/stats</c> endpoint
/// (spec 004). Uses the default in-memory store. Confirms ordering, the configurable cap, that the
/// payload carries no PII, and that it is never exposed without the owner key.
/// </summary>
public class LeaderboardEndpointTests
{
    private const string OwnerKey = "test-owner-key-123";

    private static WebApplicationFactory<Program> Factory(int? leaderboardSize = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.ConfigureAppConfiguration((_, cfg) =>
            {
                var dict = new Dictionary<string, string?>
                {
                    ["FeatureFlags:Waitlist"] = "true",
                    ["Waitlist:StatsApiKey"] = OwnerKey,
                };
                if (leaderboardSize is int n) dict["Waitlist:LeaderboardSize"] = n.ToString();
                cfg.AddInMemoryCollection(dict);
            }));

    private static async Task<string> JoinAsync(HttpClient client, string email, string? referral = null)
    {
        var res = await client.PostAsJsonAsync("/waitlist", new { email, @ref = referral });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var body = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement;
        return body.GetProperty("referralCode").GetString()!;
    }

    private static async Task CreditAsync(HttpClient client, string referrerCode, int times)
    {
        for (var i = 0; i < times; i++)
            await JoinAsync(client, $"{Guid.NewGuid():N}@example.com", referrerCode);
    }

    private static async Task<(JsonElement stats, string raw)> StatsAsync(HttpClient client)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, "/waitlist/stats");
        req.Headers.Add("X-Api-Key", OwnerKey);
        var res = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var raw = await res.Content.ReadAsStringAsync();
        return (JsonDocument.Parse(raw).RootElement, raw);
    }

    [Fact]
    public async Task Stats_returns_ordered_leaderboard_with_no_pii()
    {
        using var client = Factory().CreateClient();
        var a = await JoinAsync(client, "a@example.com"); // position 1
        var b = await JoinAsync(client, "b@example.com"); // position 2
        await CreditAsync(client, b, 1);
        await CreditAsync(client, a, 2); // a has more referrals than b

        var (stats, raw) = await StatsAsync(client);
        var top = stats.GetProperty("topReferrers");

        Assert.Equal(2, top.GetArrayLength());

        var first = top[0];
        Assert.Equal(a, first.GetProperty("code").GetString());
        Assert.Equal(2, first.GetProperty("referrals").GetInt32());
        Assert.True(first.TryGetProperty("position", out _));
        Assert.False(first.TryGetProperty("email", out _)); // projection drops email

        Assert.Equal(b, top[1].GetProperty("code").GetString()); // fewer referrals -> ranked lower

        Assert.DoesNotContain("@example.com", raw); // no joiner address leaks into the leaderboard
    }

    [Fact]
    public async Task Leaderboard_is_empty_without_referrals()
    {
        using var client = Factory().CreateClient();
        await JoinAsync(client, "a@example.com");
        await JoinAsync(client, "b@example.com");

        var (stats, _) = await StatsAsync(client);
        Assert.Equal(0, stats.GetProperty("topReferrers").GetArrayLength());
        Assert.Equal(2, stats.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Leaderboard_respects_configured_size()
    {
        using var client = Factory(leaderboardSize: 1).CreateClient();
        var a = await JoinAsync(client, "a@example.com");
        var b = await JoinAsync(client, "b@example.com");
        await CreditAsync(client, a, 2);
        await CreditAsync(client, b, 1);

        var (stats, _) = await StatsAsync(client);
        var top = stats.GetProperty("topReferrers");
        Assert.Equal(1, top.GetArrayLength());
        Assert.Equal(a, top[0].GetProperty("code").GetString()); // only the single highest
    }

    [Fact]
    public async Task Leaderboard_not_exposed_without_owner_key()
    {
        using var client = Factory().CreateClient();
        var code = await JoinAsync(client, "a@example.com");
        await CreditAsync(client, code, 1);

        var res = await client.GetAsync("/waitlist/stats"); // no credential
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        Assert.DoesNotContain("topReferrers", await res.Content.ReadAsStringAsync());
    }
}
