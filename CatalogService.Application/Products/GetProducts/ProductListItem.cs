using CatalogService.Domain.Products;

namespace CatalogService.Application.Products.GetProducts;

public class ProductListItem
{
    public required Guid ProductId { get; init; }
    public required string Title { get; init; }
    public long PriceMinor { get; init; }
    public required string Size { get; init; }
    public AvailabilityStatus Status { get; init; }
    public Guid? ImageId { get; init; }
}
