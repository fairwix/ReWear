using CatalogService.Domain.Products;

namespace CatalogService.Application.Products.GetProductsByIds;

public class ProductLookupItem
{
    public Guid ProductId { get; init; }
    public required string Title { get; init; }
    public long PriceMinor { get; init; }
    public AvailabilityStatus Status { get; init; }
}
