using CatalogService.Domain.Products;

namespace CatalogService.Application.Products.CreateProduct;

public class CreateProductResult
{
    public Guid ProductId { get; init; }
    public AvailabilityStatus Status { get; init; }
}
