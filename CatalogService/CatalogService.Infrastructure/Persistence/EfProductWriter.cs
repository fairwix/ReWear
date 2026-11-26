using CatalogService.Application.Products.CreateProduct;
using CatalogService.Domain.Products;

namespace CatalogService.Infrastructure.Persistence;

public class EfProductWriter : IProductWriter
{
    private readonly CatalogDbContext _context;

    public EfProductWriter(CatalogDbContext context)
    {
        _context = context;
    }

    public async Task CreateAsync(Product product, ProductDetails productDetails, Availability availability,
        CancellationToken cancellationToken)
    {
        _context.Products.Add(product);
        _context.ProductDetails.Add(productDetails);
        _context.Availabilities.Add(availability);
        await _context.SaveChangesAsync(cancellationToken);
    }
}
