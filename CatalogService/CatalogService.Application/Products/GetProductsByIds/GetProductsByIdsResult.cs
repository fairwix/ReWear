namespace CatalogService.Application.Products.GetProductsByIds;

public class GetProductsByIdsResult
{
    public required IReadOnlyList<ProductLookupItem> Items { get; init; }
    public required IReadOnlyList<Guid> MissingIds { get; init; }
}
