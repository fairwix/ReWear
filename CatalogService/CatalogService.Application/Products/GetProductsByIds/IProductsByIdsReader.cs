namespace CatalogService.Application.Products.GetProductsByIds;

public interface IProductsByIdsReader
{
    Task<GetProductsByIdsResult> GetByIdsAsync(
        IReadOnlyList<Guid> productIds,
        CancellationToken cancellationToken);
}
