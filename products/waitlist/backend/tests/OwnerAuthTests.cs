using Microsoft.AspNetCore.Http;
using Xunit;

namespace Waitlist.Tests;

public class OwnerAuthTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("k", true)]
    public void Is_configured_only_when_key_present(string? key, bool expected)
        => Assert.Equal(expected, OwnerAuth.IsConfigured(key));

    [Theory]
    [InlineData("secret", "secret", true)]
    [InlineData("secret", "nope", false)]
    [InlineData("secret", "", false)]
    [InlineData("secret", null, false)]
    [InlineData("", "secret", false)]   // not configured -> never authorized
    [InlineData(null, "secret", false)]
    public void Authorizes_only_an_exact_match(string? configured, string? presented, bool expected)
        => Assert.Equal(expected, OwnerAuth.IsAuthorized(presented, configured));

    [Fact]
    public void Extracts_key_from_bearer_header()
    {
        var headers = new HeaderDictionary { ["Authorization"] = "Bearer abc123" };
        Assert.Equal("abc123", OwnerAuth.ExtractKey(headers));
    }

    [Fact]
    public void Extracts_key_from_api_key_header()
    {
        var headers = new HeaderDictionary { ["X-Api-Key"] = "xyz789" };
        Assert.Equal("xyz789", OwnerAuth.ExtractKey(headers));
    }

    [Fact]
    public void Returns_null_when_no_credential_header()
        => Assert.Null(OwnerAuth.ExtractKey(new HeaderDictionary()));
}
