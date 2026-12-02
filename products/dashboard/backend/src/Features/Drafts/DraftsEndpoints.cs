using Dashboard.Infrastructure;

namespace Dashboard.Features.Drafts;

public static class DraftsEndpoints
{
    public static IServiceCollection AddDrafts(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(new DraftStore(DraftStore.DefaultPath(configuration)));
        services.AddSingleton<DraftHandlers>();
        return services;
    }

    public static WebApplication MapDrafts(this WebApplication app)
    {
        app.MapGet("/api/drafts", (DraftStore store) => Http.Json(store.All()));

        app.MapPost("/api/drafts", (NewDraft input, DraftHandlers handlers) =>
        {
            var (draft, error) = handlers.Handle(new CreateDraft(input));
            // 400 with the reason, not a silent default: the owner typed this and needs to know
            // which field was wrong.
            return error is not null
                ? Http.Json(new { error }, StatusCodes.Status400BadRequest)
                : Http.Json(draft!, StatusCodes.Status201Created);
        });

        // POST, not PUT: creating a GitHub issue is not idempotent, and the store's
        // `issue_number IS NULL` guard is what makes a second attempt safe rather than the verb.
        app.MapPost("/api/drafts/{id:long}/promote", async (
            long id, DraftHandlers handlers, CancellationToken ct) =>
        {
            var result = await handlers.Handle(new PromoteDraft(id), ct);
            return Http.Json(result,
                result.Ok ? StatusCodes.Status200OK : StatusCodes.Status409Conflict);
        });

        app.MapDelete("/api/drafts/{id:long}", (long id, DraftHandlers handlers) =>
        {
            var (ok, error) = handlers.Handle(new DeleteDraft(id));
            return ok
                ? Results.NoContent()
                : Http.Json(new { error = error ?? "could not delete" },
                    StatusCodes.Status409Conflict);
        });

        return app;
    }
}
