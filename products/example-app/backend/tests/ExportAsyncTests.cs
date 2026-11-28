using System.Net;
using System.Text.Json;
using ExampleApp.Export;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace ExampleApp.Tests;

// Slice 4: POST /export creates a job; poll it; download from a time-limited link.
public class ExportAsyncTests
{
    private static WebApplicationFactory<Program> Factory(bool enabled) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.ConfigureAppConfiguration((_, cfg) =>
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["FeatureFlags:SelfServeExport"] = enabled ? "true" : "false",
                })));

    private static HttpRequestMessage AsUser(HttpMethod method, string url, string userId)
    {
        var req = new HttpRequestMessage(method, url);
        req.Headers.Add("X-User-Id", userId);
        return req;
    }

    [Fact]
    public async Task Post_creates_job_then_poll_then_download_only_callers_data()
    {
        using var client = Factory(true).CreateClient();

        // 1. Create the job.
        var create = await client.SendAsync(AsUser(HttpMethod.Post, "/export", "user-a"));
        Assert.Equal(HttpStatusCode.Accepted, create.StatusCode);
        using var created = JsonDocument.Parse(await create.Content.ReadAsStringAsync());
        var jobId = created.RootElement.GetProperty("jobId").GetString()!;

        // 2. Poll the job -> Ready with a download URL.
        var status = await client.SendAsync(AsUser(HttpMethod.Get, $"/export/jobs/{jobId}", "user-a"));
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);
        using var statusDoc = JsonDocument.Parse(await status.Content.ReadAsStringAsync());
        Assert.Equal("Ready", statusDoc.RootElement.GetProperty("status").GetString());
        var downloadUrl = statusDoc.RootElement.GetProperty("downloadUrl").GetString()!;

        // 3. Download -> only user-a's data.
        var file = await client.GetAsync(downloadUrl);
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        var items = JsonSerializer.Deserialize<UserRecord[]>(await file.Content.ReadAsStringAsync())!;
        Assert.Equal(2, items.Length);
        Assert.All(items, r => Assert.Equal("user-a", r.OwnerUserId));
    }

    [Fact]
    public async Task Expired_or_unknown_download_token_is_gone()
    {
        using var client = Factory(true).CreateClient();
        var res = await client.GetAsync("/export/download/does-not-exist");
        Assert.Equal(HttpStatusCode.Gone, res.StatusCode);
    }

    [Fact]
    public async Task Post_respects_flag_and_auth_gates()
    {
        using (var off = Factory(false).CreateClient())
        {
            var res = await off.SendAsync(AsUser(HttpMethod.Post, "/export", "user-a"));
            Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        }
        using (var on = Factory(true).CreateClient())
        {
            var res = await on.PostAsync("/export", null); // no X-User-Id
            Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        }
    }
}
