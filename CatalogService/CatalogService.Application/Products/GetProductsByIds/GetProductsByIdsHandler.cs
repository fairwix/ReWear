namespace CatalogService.Application.Products.GetProductsByIds;

public class GetProductsByIdsHandler
{
    private readonly IProductsByIdsReader _reader;

    public GetProductsByIdsHandler(IProductsByIdsReader reader)
    {
        _reader = reader;
    }

    public Task<GetProductsByIdsResult> HandleAsync(
        IReadOnlyList<Guid> productIds,
        CancellationToken cancellationToken)
    {
        return _reader.GetByIdsAsync(productIds, cancellationToken);
    }
}
