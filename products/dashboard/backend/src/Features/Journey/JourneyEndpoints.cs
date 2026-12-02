using Dashboard.Infrastructure;

namespace Dashboard.Features.Journey;

public static class JourneyEndpoints
{
    public static IServiceCollection AddJourney(this IServiceCollection services)
    {
        services.AddSingleton<ListJourneyHandler>();
        return services;
    }

    public static WebApplication MapJourney(this WebApplication app)
    {
        // `product` is an untrusted query value. It is only ever compared against product names
        // already read from disk, never used to build a path.
        app.MapGet("/api/journey", async (
            string? product, ListJourneyHandler handler, CancellationToken ct) =>
            Http.Json(await handler.Handle(new ListJourney(product), ct)));

        return app;
    }
}
