using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace ExampleApp.Tests;

internal static class TestAuth
{
    // Re-authenticate and return a step-up token (seeded creds: user-a/pw-a, user-b/pw-b).
    public static async Task<string> StepUpAsync(HttpClient client, string userId, string password)
    {
        var res = await client.PostAsync("/auth/step-up",
            new StringContent(JsonSerializer.Serialize(new { userId, password }), Encoding.UTF8, "application/json"));
        res.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("token").GetString()!;
    }

    // A request carrying a step-up token in the Authorization header.
    public static HttpRequestMessage WithStepUp(HttpMethod method, string url, string token)
    {
        var req = new HttpRequestMessage(method, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("StepUp", token);
        return req;
    }
}
