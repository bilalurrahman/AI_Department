using Dashboard.Features.Department;
using Dashboard.Infrastructure;

namespace Dashboard.Features.Products;

public static class ProductsEndpoints
{
    public static IServiceCollection AddProducts(this IServiceCollection services)
    {
        services.AddSingleton<ListProductsHandler>();
        services.AddSingleton<GetProductPanelHandler>();
        return services;
    }

    public static WebApplication MapProducts(this WebApplication app)
    {
        app.MapGet("/api/products", (ListProductsHandler handler) =>
            Http.Json(handler.Handle(new ListProducts())));

        // The name is matched against the directories on disk by the handler, so a name that is
        // not a product is a 404 rather than a path reaching the filesystem.
        app.MapGet("/api/products/{name}", async (
            string name, GetProductPanelHandler handler, CancellationToken ct) =>
        {
            var panel = await handler.Handle(new GetProductPanel(name), ct);
            return panel is null
                ? Http.Json(new { error = $"no product named '{name}'" }, StatusCodes.Status404NotFound)
                : Http.Json(panel);
        });

        app.MapGet("/api/department", (RepoFiles files) =>
            Http.Json(Progress.Read(files)));

        return app;
    }
}
