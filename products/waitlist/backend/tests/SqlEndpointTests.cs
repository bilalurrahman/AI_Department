using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Waitlist.Tests;

/// <summary>
/// Proves the wired SQL path end to end: a configured connection string selects the SQL store, and
/// the endpoints serve requests through it. The SqlServer provider is swapped for an open Sqlite
/// connection so this runs on CI with no SQL Server, while still going through the real DI + scoping.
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
            b.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["FeatureFlags:Waitlist"] = "true",
                ["Waitlist:StatsApiKey"] = OwnerKey,
                ["ConnectionStrings:Default"] = "Server=sql-selected-but-overridden;Database=x;",
            }));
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
    public async Task Join_persists_and_status_hides_pii_via_sql()
    {
        using var client = Factory().CreateClient();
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
        using var client = Factory().CreateClient();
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
}
