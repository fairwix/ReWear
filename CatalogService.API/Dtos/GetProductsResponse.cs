namespace CatalogService.API.Dtos;

public class GetProductsResponse
{
    public required IReadOnlyList<ProductListItemResponse> Items { get; init; }
    public int Page { get; init; }
    public int Total { get; init; }
}
