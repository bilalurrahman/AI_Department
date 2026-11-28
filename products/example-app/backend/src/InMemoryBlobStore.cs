using System.Collections.Concurrent;

namespace ExampleApp.Export;

public sealed record StoredBlob(byte[] Content, string ContentType, DateTimeOffset ExpiresAt);

/// <summary>Time-limited blob storage. A token is a one-time opaque handle; reads past expiry fail.</summary>
public interface IBlobStore
{
    string Put(byte[] content, string contentType, DateTimeOffset expiresAt);
    bool TryGet(string token, out StoredBlob blob);
}

/// <summary>
/// In-memory simulation of expiring blob storage (slice 4). Real deployment: Azure Blob Storage
/// with a time-limited signed URL. Expiry is evaluated against the injected clock.
/// </summary>
public sealed class InMemoryBlobStore(IClock clock) : IBlobStore
{
    private readonly ConcurrentDictionary<string, StoredBlob> _blobs = new();

    public string Put(byte[] content, string contentType, DateTimeOffset expiresAt)
    {
        var token = Guid.NewGuid().ToString("N");
        _blobs[token] = new StoredBlob(content, contentType, expiresAt);
        return token;
    }

    public bool TryGet(string token, out StoredBlob blob)
    {
        if (_blobs.TryGetValue(token, out var found) && clock.UtcNow < found.ExpiresAt)
        {
            blob = found;
            return true;
        }
        blob = default!;
        return false;
    }
}
