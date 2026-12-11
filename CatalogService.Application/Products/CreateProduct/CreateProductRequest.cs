namespace CatalogService.Application.Products.CreateProduct;

public class CreateProductRequest
{
   public required string Title { get; init; }
   public required string Description { get; init; }
   public required string Category { get; init; }
   public required string Size { get; init; }
   public required long PriceMinor { get; init; }
   public required string Brand { get; init; }
   public required string Condition { get; init; }
   
}