using System.Text;

namespace Songs.Features.Favourites;

/// <summary>
/// The opaque page cursor for the favourites list. It encodes the last <c>Id</c> the client saw.
/// </summary>
/// <remarks>
/// Opaque <em>by contract</em>, so the encoding can change without breaking clients — but it is
/// NOT a security boundary. It is client-supplied input and is treated as untrusted: a malformed
/// value is a clean rejection, never an exception. There is nothing to protect inside it; the
/// favourites list is a single shared list with no identity (spec 006), so a row id leaks nothing.
/// If per-user lists ever arrive, this has to become per-user and that is a breaking change.
/// </remarks>
public static class Cursor
{
    /// <summary>Encodes the id to resume after.</summary>
    public static string Encode(int lastId) =>
        Convert.ToBase64String(Encoding.ASCII.GetBytes(lastId.ToString()));

    /// <summary>
    /// Decodes a client-supplied cursor. Returns false for anything that is not a positive integer
    /// in valid base64 — including empty, over-long, non-numeric, zero and negative values.
    /// </summary>
    public static bool TryDecode(string? value, out int afterId)
    {
        afterId = 0;
        if (string.IsNullOrWhiteSpace(value) || value.Length > 32)
            return false;

        Span<byte> buffer = stackalloc byte[24];
        if (!Convert.TryFromBase64String(value, buffer, out var written) || written == 0)
            return false;

        // Only assign on success: a rejected cursor must leave afterId at 0, so a caller that
        // ignores the bool cannot end up paging from a negative or nonsense id.
        if (!int.TryParse(Encoding.ASCII.GetString(buffer[..written]), out var parsed) || parsed <= 0)
            return false;

        afterId = parsed;
        return true;
    }
}
