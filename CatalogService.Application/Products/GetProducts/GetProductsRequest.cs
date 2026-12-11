using CatalogService.Domain.Catalog;

namespace CatalogService.Application.Products.GetProducts;

public class GetProductsRequest
{
    public int Page { get; init; }
    public int PageSize { get; init; }
    public string? Category { get; init; }
    public string? Size { get; init; }
    public long? MaxPriceMinor { get; init; }
    public long? MinPriceMinor { get; init; }
    public ProductSort? Sort { get; init; }
    public Guid? PageId { get; init; }
    public Guid? PresetId { get; init; }

    public GetProductsRequest(
        int page = 1,
        int pageSize = 20,
        string? category = null,
        ProductSort? productSort = null)
    {
        Page = page;
        PageSize = pageSize;
        Category = category;
        Sort = productSort;
    }
}