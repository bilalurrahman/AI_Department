using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Waitlist.Tests;

/// <summary>
/// End-to-end confirmation-email behaviour via the join endpoint, using a spy <see cref="IEmailSender"/>
/// so nothing leaves the process. Covers the spec-003 acceptance criteria.
/// </summary>
public class EmailConfirmationTests
{
    private sealed class SpyEmailSender : IEmailSender
    {
        public List<EmailMessage> Sent { get; } = new();
        public Exception? ThrowOnSend { get; set; }

        public Task SendAsync(EmailMessage message, CancellationToken ct = default)
        {
            if (ThrowOnSend is not null)
                throw ThrowOnSend;
            Sent.Add(message);
            return Task.CompletedTask;
        }
    }

    private static WebApplicationFactory<Program> Factory(SpyEmailSender spy, bool emailsEnabled) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["FeatureFlags:Waitlist"] = "true",
                ["FeatureFlags:WaitlistEmails"] = emailsEnabled ? "true" : "false",
                ["Waitlist:PublicBaseUrl"] = "https://waitlist.example",
            }));
            b.ConfigureServices(services =>
            {
                services.RemoveAll<IEmailSender>();
                services.AddSingleton<IEmailSender>(spy);
            });
        });

    private static Task<HttpResponseMessage> JoinAsync(HttpClient client, string email, string? referral = null)
        => client.PostAsJsonAsync("/waitlist", new { email, @ref = referral });

    [Fact]
    public async Task New_join_sends_one_confirmation_with_position_and_link()
    {
        var spy = new SpyEmailSender();
        using var client = Factory(spy, emailsEnabled: true).CreateClient();

        var res = await JoinAsync(client, "a@example.com");
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);

        var msg = Assert.Single(spy.Sent);
        Assert.Equal("a@example.com", msg.To);
        Assert.Contains("#1", msg.Subject);
        Assert.Contains("https://waitlist.example/?ref=", msg.TextBody);
    }

    [Fact]
    public async Task Rejoin_sends_no_second_email()
    {
        var spy = new SpyEmailSender();
        using var client = Factory(spy, emailsEnabled: true).CreateClient();

        await JoinAsync(client, "a@example.com");
        await JoinAsync(client, "A@example.com"); // idempotent (case-insensitive)

        Assert.Single(spy.Sent); // still exactly one
    }

    [Fact]
    public async Task Invalid_email_sends_nothing()
    {
        var spy = new SpyEmailSender();
        using var client = Factory(spy, emailsEnabled: true).CreateClient();

        var res = await JoinAsync(client, "not-an-email");
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Empty(spy.Sent);
    }

    [Fact]
    public async Task Emails_flag_off_sends_nothing_but_join_succeeds()
    {
        var spy = new SpyEmailSender();
        using var client = Factory(spy, emailsEnabled: false).CreateClient();

        var res = await JoinAsync(client, "a@example.com");
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        Assert.Empty(spy.Sent);
    }

    [Fact]
    public async Task Sender_failure_does_not_fail_the_join()
    {
        var spy = new SpyEmailSender { ThrowOnSend = new InvalidOperationException("provider down") };
        using var client = Factory(spy, emailsEnabled: true).CreateClient();

        var res = await JoinAsync(client, "a@example.com");
        Assert.Equal(HttpStatusCode.Created, res.StatusCode); // join still succeeds
        Assert.Empty(spy.Sent); // threw before recording
    }
}
