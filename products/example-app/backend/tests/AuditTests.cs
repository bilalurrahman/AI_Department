using ExampleApp.Export;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace ExampleApp.Tests;

// Slice 5: every step-up and every export is written to the audit log (who, when, format, count).
public class AuditTests
{
    private static WebApplicationFactory<Program> Factory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.ConfigureAppConfiguration((_, cfg) =>
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["FeatureFlags:SelfServeExport"] = "true",
                })));

    [Fact]
    public async Task Export_and_step_up_are_recorded_in_the_audit_log()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();

        var token = await TestAuth.StepUpAsync(client, "user-a", "pw-a");
        var res = await client.SendAsync(TestAuth.WithStepUp(HttpMethod.Get, "/export", token));
        res.EnsureSuccessStatusCode();

        var audit = factory.Services.GetRequiredService<IAuditLog>();

        Assert.Contains(audit.Entries, e => e is { Action: "step-up", UserId: "user-a" });

        var export = Assert.Single(audit.Entries, e => e.Action == "export");
        Assert.Equal("user-a", export.UserId);
        Assert.Equal("json", export.Format);
        Assert.Equal(2, export.RecordCount); // user-a owns 2 records
    }
}
