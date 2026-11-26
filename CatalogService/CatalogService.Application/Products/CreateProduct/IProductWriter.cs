using CatalogService.Domain.Products;

namespace CatalogService.Application.Products.CreateProduct;

public interface IProductWriter
{
    public Task CreateAsync(Product product, ProductDetails productDetails, Availability availability, CancellationToken cancellationToken );
}
