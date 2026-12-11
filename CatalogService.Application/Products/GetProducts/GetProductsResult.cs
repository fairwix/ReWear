namespace CatalogService.Application.Products.GetProducts;

public class GetProductsResult
{
    public required IReadOnlyList<ProductListItem> Items { get; init; }
    public int Page { get; init; }
    public int Total { get; init; }
}