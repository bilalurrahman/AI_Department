using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Waitlist.Tests;

/// <summary>
/// Proves the wired SQL path end to end: a configured connection string selects the SQL store, and
/// the endpoints serve requests through it. The SqlServer provider is swapped for an open Sqlite
/// connection so this runs on CI with no SQL Server, while still going through the real DI + scoping.
/// The two store-type assertions are load-bearing: they are what proves these tests reach SQL at all.
/// </summary>
public class SqlEndpointTests : IDisposable
{
    private const string OwnerKey = "test-owner-key-123";
    private readonly SqliteConnection _conn;

    public SqlEndpointTests()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();
        using var ctx = new WaitlistDbContext(
            new DbContextOptionsBuilder<WaitlistDbContext>().UseSqlite(_conn).Options);
        ctx.Database.EnsureCreated();
    }

    public void Dispose() => _conn.Dispose();

    private WebApplicationFactory<Program> Factory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            // UseSetting, not ConfigureAppConfiguration: Program reads the connection string while
            // it builds the app, which happens before ConfigureAppConfiguration callbacks are
            // applied. A value added there arrives too late to pick the store, and the test would
            // silently run against the in-memory one. UseSetting lands in the builder's
            // configuration early enough. (The store-type assertions below are what keep this
            // honest — without them, every test here would pass without touching SQL at all.)
            b.UseSetting("FeatureFlags:Waitlist", "true");
            b.UseSetting("Waitlist:StatsApiKey", OwnerKey);
            // A connection string being present is what selects the SQL store; the value is
            // replaced below, so nothing here points at a real server.
            b.UseSetting("ConnectionStrings:Default", "Server=sql-selected-but-overridden;Database=x;");
            b.ConfigureServices(services =>
            {
                // Replace the SqlServer options registered by Program with the open Sqlite connection.
                services.RemoveAll<DbContextOptions<WaitlistDbContext>>();
                services.AddDbContext<WaitlistDbContext>(o => o.UseSqlite(_conn));
            });
        });

    private static async Task<JsonElement> JoinAsync(HttpClient client, string email, string? referral = null)
    {
        var res = await client.PostAsJsonAsync("/waitlist", new { email, @ref = referral });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement;
    }

    [Fact]
    public void A_configured_connection_string_selects_the_sql_store()
    {
        using var factory = Factory();
        using var scope = factory.Services.CreateScope();

        Assert.IsType<SqlWaitlistStore>(scope.ServiceProvider.GetRequiredService<IWaitlistStore>());
    }

    [Fact]
    public void No_connection_string_keeps_the_in_memory_store()
    {
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(b => b.UseSetting("FeatureFlags:Waitlist", "true"));
        using var scope = factory.Services.CreateScope();

        Assert.IsType<InMemoryWaitlistStore>(scope.ServiceProvider.GetRequiredService<IWaitlistStore>());
    }

    [Fact]
    public async Task Join_persists_and_status_hides_pii_via_sql()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        var join = await JoinAsync(client, "a@example.com");
        Assert.Equal(1, join.GetProperty("position").GetInt32());
        var code = join.GetProperty("referralCode").GetString()!;

        var res = await client.GetAsync($"/waitlist/{code}");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var raw = await res.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(raw);
        Assert.Equal(1, doc.RootElement.GetProperty("position").GetInt32());
        Assert.DoesNotContain("a@example.com", raw);
    }

    [Fact]
    public async Task Idempotent_join_and_referral_persist_across_requests_via_sql()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        var a = await JoinAsync(client, "a@example.com");
        var codeA = a.GetProperty("referralCode").GetString()!;

        await JoinAsync(client, "A@example.com"); // idempotent rejoin (different case)
        await JoinAsync(client, "b@example.com", referral: codeA);

        var statsReq = new HttpRequestMessage(HttpMethod.Get, "/waitlist/stats");
        statsReq.Headers.Add("X-Api-Key", OwnerKey);
        var stats = await client.SendAsync(statsReq);
        using var statsDoc = JsonDocument.Parse(await stats.Content.ReadAsStringAsync());
        Assert.Equal(2, statsDoc.RootElement.GetProperty("total").GetInt32()); // a + b, not 3

        var status = await client.GetAsync($"/waitlist/{codeA}");
        using var statusDoc = JsonDocument.Parse(await status.Content.ReadAsStringAsync());
        Assert.Equal(1, statusDoc.RootElement.GetProperty("referrals").GetInt32());
    }

    [Fact]
    public async Task The_waitlist_outlives_the_application_that_wrote_it()
    {
        // The strongest form of the persistence claim, and the one no unit test can make: tear the
        // whole app down and build a new one over the same database. This is what restarting the
        // backend does. It only means anything because the store-type assertion above holds.
        string code;
        using (var first = Factory())
        using (var client = first.CreateClient())
        {
            code = (await JoinAsync(client, "a@example.com")).GetProperty("referralCode").GetString()!;
        }

        using var second = Factory();
        using var afterRestart = second.CreateClient();

        var res = await afterRestart.GetAsync($"/waitlist/{code}");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        Assert.Equal(1, doc.RootElement.GetProperty("position").GetInt32());
    }

    [Fact]
    public async Task Owner_leaderboard_ranks_through_the_sql_store()
    {
        // TopReferrers is the one store read pushed to the database as ORDER BY ... LIMIT, so it is
        // the one most able to behave differently through the real provider than in a unit test.
        using var factory = Factory();
        using var client = factory.CreateClient();

        var one = (await JoinAsync(client, "one@example.com")).GetProperty("referralCode").GetString()!;
        var two = (await JoinAsync(client, "two@example.com")).GetProperty("referralCode").GetString()!;
        await JoinAsync(client, "x@example.com", referral: two);
        await JoinAsync(client, "y@example.com", referral: two);
        await JoinAsync(client, "z@example.com", referral: one);

        var req = new HttpRequestMessage(HttpMethod.Get, "/waitlist/stats");
        req.Headers.Add("X-Api-Key", OwnerKey);
        using var doc = JsonDocument.Parse(await (await client.SendAsync(req)).Content.ReadAsStringAsync());
        var top = doc.RootElement.GetProperty("topReferrers");

        // two (2 referrals) ahead of one (1); the three joiners with none are excluded entirely.
        Assert.Equal(2, top.GetArrayLength());
        Assert.Equal(two, top[0].GetProperty("code").GetString());
        Assert.Equal(2, top[0].GetProperty("referrals").GetInt32());
        Assert.Equal(one, top[1].GetProperty("code").GetString());
        Assert.Equal(1, top[1].GetProperty("referrals").GetInt32());
    }
}
