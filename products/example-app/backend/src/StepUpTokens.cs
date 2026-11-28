using System.Collections.Concurrent;

namespace ExampleApp.Export;

/// <summary>
/// Short-lived "step-up" tokens that prove a user re-authenticated recently (spec 001: re-auth
/// immediately before export). The token carries the identity, so the caller cannot assert who they
/// are — it is resolved from the token, not from a client-supplied header.
/// In-memory simulation; a real deployment uses an IdP (OIDC step-up / acr) and signed tokens.
/// </summary>
public interface IStepUpTokens
{
    string Issue(string userId, DateTimeOffset expiresAt);
    bool TryResolve(string token, out string userId);
}

public sealed class InMemoryStepUpTokens(IClock clock) : IStepUpTokens
{
    private readonly ConcurrentDictionary<string, (string UserId, DateTimeOffset ExpiresAt)> _tokens = new();

    public string Issue(string userId, DateTimeOffset expiresAt)
    {
        var token = Guid.NewGuid().ToString("N");
        _tokens[token] = (userId, expiresAt);
        return token;
    }

    public bool TryResolve(string token, out string userId)
    {
        if (!string.IsNullOrEmpty(token)
            && _tokens.TryGetValue(token, out var entry)
            && clock.UtcNow < entry.ExpiresAt)
        {
            userId = entry.UserId;
            return true;
        }
        userId = "";
        return false;
    }
}
