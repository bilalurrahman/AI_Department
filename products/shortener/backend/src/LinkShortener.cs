using System.Collections.Concurrent;
using System.Text;

namespace Shortener;

/// <summary>Stores URLs and hands back short codes; resolves a code back to its URL.</summary>
public interface ILinkStore
{
    string Add(string url);
    bool TryGet(string code, out string url);
}

public sealed class InMemoryLinkStore : ILinkStore
{
    private readonly ConcurrentDictionary<string, string> _byCode = new();
    private int _seq;

    public string Add(string url)
    {
        var code = ShortCode.Encode(Interlocked.Increment(ref _seq));
        _byCode[code] = url;
        return code;
    }

    public bool TryGet(string code, out string url) => _byCode.TryGetValue(code, out url!);
}

/// <summary>Base62 encoding of a positive sequence number — short, URL-safe codes.</summary>
public static class ShortCode
{
    private const string Alphabet = "0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";

    public static string Encode(int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        if (value == 0) return "0";
        var sb = new StringBuilder();
        for (var n = value; n > 0; n /= 62)
            sb.Insert(0, Alphabet[n % 62]);
        return sb.ToString();
    }
}

public static class UrlValidation
{
    public static bool IsValidHttpUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);
}
