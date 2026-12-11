using CatalogService.Domain.Catalog;

namespace CatalogService.Application.Products.GetProducts;

public interface IProductListReader
{
    Task<GetProductsResult> GetProductsAsync(GetProductsRequest request, CancellationToken cancellationToken);
    Task<SearchPreset?> GetPresetAsync(
        Guid presetId,
        CancellationToken cancellationToken);
}