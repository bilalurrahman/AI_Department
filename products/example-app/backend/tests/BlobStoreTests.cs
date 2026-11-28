using System.Text;
using ExampleApp.Export;
using Xunit;

namespace ExampleApp.Tests;

public sealed class FakeClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
}

public class BlobStoreTests
{
    [Fact]
    public void Blob_is_retrievable_before_expiry_with_same_content()
    {
        var clock = new FakeClock();
        var store = new InMemoryBlobStore(clock);
        var token = store.Put(Encoding.UTF8.GetBytes("hello"), "text/plain", clock.UtcNow.AddHours(24));

        Assert.True(store.TryGet(token, out var blob));
        Assert.Equal("hello", Encoding.UTF8.GetString(blob.Content));
        Assert.Equal("text/plain", blob.ContentType);
    }

    [Fact]
    public void Blob_is_gone_after_expiry()
    {
        var clock = new FakeClock();
        var store = new InMemoryBlobStore(clock);
        var token = store.Put(Encoding.UTF8.GetBytes("hello"), "text/plain", clock.UtcNow.AddHours(24));

        clock.UtcNow = clock.UtcNow.AddHours(25); // link now older than 24h

        Assert.False(store.TryGet(token, out _));
    }

    [Fact]
    public void Unknown_token_is_not_found()
    {
        var store = new InMemoryBlobStore(new FakeClock());
        Assert.False(store.TryGet("nope", out _));
    }
}
