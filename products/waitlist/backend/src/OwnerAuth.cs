using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;

namespace Waitlist;

/// <summary>
/// Owner authentication for the stats endpoint. Fail-closed: when no key is configured the endpoint
/// is treated as unavailable (never anonymously readable). Keys come from configuration (dev:
/// user-secrets or env; prod: Key Vault) — never committed, never logged.
/// </summary>
public static class OwnerAuth
{
    /// <summary>Whether an owner key is configured at all. If not, stats must not be exposed.</summary>
    public static bool IsConfigured(string? configuredKey) => !string.IsNullOrEmpty(configuredKey);

    /// <summary>Constant-time comparison of the presented key against the configured key.</summary>
    public static bool IsAuthorized(string? presentedKey, string? configuredKey)
    {
        if (string.IsNullOrEmpty(configuredKey) || string.IsNullOrEmpty(presentedKey))
            return false;

        var presented = Encoding.UTF8.GetBytes(presentedKey);
        var configured = Encoding.UTF8.GetBytes(configuredKey);
        return CryptographicOperations.FixedTimeEquals(presented, configured);
    }

    /// <summary>Reads the key from <c>Authorization: Bearer &lt;key&gt;</c> or <c>X-Api-Key: &lt;key&gt;</c>.</summary>
    public static string? ExtractKey(IHeaderDictionary headers)
    {
        if (headers.TryGetValue("Authorization", out var auth))
        {
            var value = auth.ToString();
            const string scheme = "Bearer ";
            if (value.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
                return value[scheme.Length..].Trim();
        }

        if (headers.TryGetValue("X-Api-Key", out var apiKey))
            return apiKey.ToString().Trim();

        return null;
    }
}
