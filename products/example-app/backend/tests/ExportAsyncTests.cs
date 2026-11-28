using System.Net;
using System.Text.Json;
using ExampleApp.Export;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace ExampleApp.Tests;

// Slices 4 & 5: POST /export creates a job (authenticated by step-up); poll it; download the file.
public class ExportAsyncTests
{
    private static WebApplicationFactory<Program> Factory(bool enabled) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.ConfigureAppConfiguration((_, cfg) =>
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["FeatureFlags:SelfServeExport"] = enabled ? "true" : "false",
                })));

    [Fact]
    public async Task Post_creates_job_then_poll_then_download_only_token_owners_data()
    {
        using var client = Factory(true).CreateClient();
        var token = await TestAuth.StepUpAsync(client, "user-a", "pw-a");

        // 1. Create the job.
        var create = await client.SendAsync(TestAuth.WithStepUp(HttpMethod.Post, "/export", token));
        Assert.Equal(HttpStatusCode.Accepted, create.StatusCode);
        using var created = JsonDocument.Parse(await create.Content.ReadAsStringAsync());
        var jobId = created.RootElement.GetProperty("jobId").GetString()!;

        // 2. Poll the job -> Ready with a download URL.
        var status = await client.GetAsync($"/export/jobs/{jobId}");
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
            var token = await TestAuth.StepUpAsync(off, "user-a", "pw-a");
            var res = await off.SendAsync(TestAuth.WithStepUp(HttpMethod.Post, "/export", token));
            Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        }
        using (var on = Factory(true).CreateClient())
        {
            var res = await on.PostAsync("/export", null); // no step-up token
            Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        }
    }
}
