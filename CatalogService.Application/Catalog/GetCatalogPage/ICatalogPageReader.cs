namespace CatalogService.Application.Catalog.GetCatalogPage;

public interface ICatalogPageReader
{
    Task<GetCatalogPageResult?> GetBySlugAsync(
        string slug,
        CancellationToken cancellationToken);
}