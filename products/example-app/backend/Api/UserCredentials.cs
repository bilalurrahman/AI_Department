namespace ExampleApp.Api;

/// <summary>
/// Verifies a re-authentication. STUB: production delegates this to an identity provider
/// (OIDC step-up) and stores no passwords. The seeded values here are fake, for the simulation only.
/// </summary>
public interface IUserCredentials
{
    bool Verify(string userId, string password);
}

public sealed class InMemoryUserCredentials : IUserCredentials
{
    // Fake credentials for the in-memory demo. Never ship a password store like this.
    private static readonly Dictionary<string, string> Seed = new()
    {
        ["user-a"] = "pw-a",
        ["user-b"] = "pw-b",
    };

    public bool Verify(string userId, string password) =>
        Seed.TryGetValue(userId, out var pw) && pw == password;
}
