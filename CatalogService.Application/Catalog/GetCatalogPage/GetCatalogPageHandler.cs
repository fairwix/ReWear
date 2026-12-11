namespace CatalogService.Application.Catalog.GetCatalogPage;

public class GetCatalogPageHandler
{
    private readonly ICatalogPageReader _reader;

    public GetCatalogPageHandler(ICatalogPageReader reader)
    {
        _reader = reader;
    }

    public async Task<GetCatalogPageResult?> HandleAsync(string slug, CancellationToken cancellationToken)
    {
        var result = await _reader.GetBySlugAsync(slug, cancellationToken);
        return result;
    }
}