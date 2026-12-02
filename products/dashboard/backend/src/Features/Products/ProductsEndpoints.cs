using Dashboard.Features.Department;
using Dashboard.Infrastructure;

namespace Dashboard.Features.Products;

public static class ProductsEndpoints
{
    public static IServiceCollection AddProducts(this IServiceCollection services)
    {
        services.AddSingleton<ListProductsHandler>();
        return services;
    }

    public static WebApplication MapProducts(this WebApplication app)
    {
        app.MapGet("/api/products", (ListProductsHandler handler) =>
            Http.Json(handler.Handle(new ListProducts())));

        app.MapGet("/api/department", (RepoFiles files) =>
            Http.Json(Progress.Read(files)));

        return app;
    }
}
