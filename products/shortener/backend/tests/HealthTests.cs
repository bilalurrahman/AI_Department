using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Shortener.Tests;

// Sample test proving the pipeline runs. Replace/extend per feature; coverage must not drop.
public class HealthTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    public HealthTests(WebApplicationFactory<Program> factory) => _factory = factory;

    [Fact]
    public async Task Health_returns_ok()
    {
        var client = _factory.CreateClient();
        var res = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }
}
