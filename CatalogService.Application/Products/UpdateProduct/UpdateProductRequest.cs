namespace CatalogService.Application.Products.UpdateProduct;

public class UpdateProductRequest
{
    public string? Title { get; init; }
    public string? Category { get; init; }
    public string? Size { get; init; }
    public string? Description { get; init; }
    public long? PriceMinor { get; init; }
    public string? Brand { get; init; }
    public string? Condition { get; init; }
    public Guid? ImageId { get; init; }
}
