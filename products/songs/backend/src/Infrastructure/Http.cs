namespace Songs.Infrastructure;

using System.Text.Json;

/// <summary>
/// Cross-cutting HTTP helpers. Genuinely shared by every slice — anything used by only one feature
/// belongs in that feature's folder instead.
/// </summary>
public static class Http
{
    /// <summary>
    /// Writes a JSON body with an explicit status code.
    /// </summary>
    /// <remarks>
    /// Deliberately <c>Results.Content</c> rather than <c>Results.Ok(object)</c>: the latter needs
    /// <c>PipeWriter.UnflushedBytes</c>, which is absent on some runtimes, and 500s under the
    /// in-memory TestServer. The eval gate enforces the same rule for <c>/health</c>.
    /// </remarks>
    public static IResult Json(object value, int status) =>
        Results.Content(JsonSerializer.Serialize(value), "application/json", statusCode: status);
}
