using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dashboard.Infrastructure;

/// <summary>
/// Cross-cutting HTTP helpers. Genuinely shared by every slice — anything used by only one feature
/// belongs in that feature's folder instead.
/// </summary>
/// <remarks>
/// The same shape as <c>products/songs/backend/src/Infrastructure/Http.cs</c>, and copied rather
/// than shared: the products are independent projects with no common library, and spec 008 does
/// not create one. The options differ, which is the other reason a shared copy would not have fit.
/// </remarks>
public static class Http
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        // Stage is serialised as "Build", not 3. The Angular client and anyone reading the API by
        // hand both need the name; a number would have to be kept in step in two places.
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Writes a JSON body with an explicit status code.</summary>
    /// <remarks>
    /// Deliberately <c>Results.Content</c> rather than <c>Results.Ok(object)</c>: the latter needs
    /// <c>PipeWriter.UnflushedBytes</c>, which is absent on some runtimes and 500s under the
    /// in-memory TestServer. The eval gate enforces the same rule for <c>/health</c>; this was hit
    /// for real while writing spec 008's integration tests.
    /// </remarks>
    public static IResult Json(object value, int status = StatusCodes.Status200OK) =>
        Results.Content(JsonSerializer.Serialize(value, Options), "application/json", statusCode: status);
}
