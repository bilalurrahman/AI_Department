using Microsoft.Extensions.Logging;

namespace Waitlist;

/// <summary>A plain-text email to send.</summary>
public sealed record EmailMessage(string To, string Subject, string TextBody);

/// <summary>
/// Sends email. An abstraction so the confirmation flow is testable offline and provider-agnostic.
/// The default (<see cref="LoggingEmailSender"/>) logs and sends nothing; a real provider sender is
/// wired via configuration in an owner-gated step (spec 003).
/// </summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken ct = default);
}

/// <summary>
/// Default sender for dev, CI, and any environment with no provider configured: records a structured
/// "would send" event with a masked recipient and sends nothing. Never logs the full address or body.
/// </summary>
public sealed class LoggingEmailSender : IEmailSender
{
    private readonly ILogger<LoggingEmailSender> _log;

    public LoggingEmailSender(ILogger<LoggingEmailSender> log) => _log = log;

    public Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        _log.LogInformation(
            "Email suppressed (no provider configured): to={Recipient} subject={Subject}",
            EmailMasking.Mask(message.To), message.Subject);
        return Task.CompletedTask;
    }
}

/// <summary>Masks an email address for logs so the raw PII never appears.</summary>
public static class EmailMasking
{
    /// <summary>"ab@example.com" -> "a***@example.com"; blank -> "(none)".</summary>
    public static string Mask(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return "(none)";

        var at = email.IndexOf('@');
        if (at <= 0)
            return "***";

        var shown = email[..1];
        var domain = email[at..]; // includes '@'
        return shown + "***" + domain;
    }
}

/// <summary>Builds the join-confirmation message. Pure — no I/O — so it is directly unit-testable.</summary>
public static class WaitlistConfirmation
{
    public static EmailMessage Build(string to, int position, string referralCode, string baseUrl)
    {
        var link = $"{baseUrl.TrimEnd('/')}/?ref={Uri.EscapeDataString(referralCode)}";
        var subject = $"You're #{position} on the waitlist";
        var body =
            $"Thanks for joining the waitlist — you're #{position} in line.\n\n" +
            $"Share your referral link to move up:\n{link}\n\n" +
            $"Check your status any time with your code: {referralCode}\n";
        return new EmailMessage(to, subject, body);
    }
}
