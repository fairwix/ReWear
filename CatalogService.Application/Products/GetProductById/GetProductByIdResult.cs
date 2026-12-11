using CatalogService.Domain.Products;

namespace CatalogService.Application.Products.GetProductById;

public class GetProductByIdResult
{
    public required Guid ProductId { get; init; }
    public required AvailabilityStatus Status { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required string Category { get; init; }
    public required string Size { get; init; }
    public required string Brand { get; init; }
    public required string Condition { get; init; }
    public required long PriceMinor { get; init; }
    public Guid? ImageId { get; init; }
    
}
