using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Waitlist.Tests;

public class EmailUnitTests
{
    [Fact]
    public void Confirmation_subject_and_body_carry_position_and_link()
    {
        var msg = WaitlistConfirmation.Build("a@example.com", 7, "w-abcd1234", "https://waitlist.example/");

        Assert.Equal("a@example.com", msg.To);
        Assert.Contains("#7", msg.Subject);
        Assert.Contains("#7", msg.TextBody);
        Assert.Contains("https://waitlist.example/?ref=w-abcd1234", msg.TextBody); // trailing slash normalised
        Assert.Contains("w-abcd1234", msg.TextBody);
    }

    [Fact]
    public void Confirmation_url_encodes_the_code()
    {
        var msg = WaitlistConfirmation.Build("a@example.com", 1, "w-a/b c", "https://x");
        Assert.Contains("/?ref=w-a%2Fb%20c", msg.TextBody);
    }

    [Theory]
    [InlineData("ab@example.com", "a***@example.com")]
    [InlineData("a@x.com", "a***@x.com")]
    [InlineData("", "(none)")]
    [InlineData("   ", "(none)")]
    [InlineData("no-at-sign", "***")]
    public void Mask_hides_the_local_part(string input, string expected)
        => Assert.Equal(expected, EmailMasking.Mask(input));

    [Fact]
    public async Task Logging_sender_sends_nothing_and_does_not_throw()
    {
        var sender = new LoggingEmailSender(NullLogger<LoggingEmailSender>.Instance);
        await sender.SendAsync(new EmailMessage("a@example.com", "hi", "body"));
        // No exception, no transport — the assertion is that it completes.
        Assert.True(true);
    }
}
