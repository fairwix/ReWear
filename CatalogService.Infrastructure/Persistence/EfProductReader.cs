using CatalogService.Application.Products.GetProductById;
using Microsoft.EntityFrameworkCore;

namespace CatalogService.Infrastructure.Persistence;

public class EfProductReader : IProductReader
{
    private readonly CatalogDbContext _catalogDbContext;

    public EfProductReader(CatalogDbContext catalogDbContext)
    {
        _catalogDbContext = catalogDbContext;
    }

    public async Task<GetProductByIdResult?> GetByIdAsync(Guid productId, CancellationToken cancellationToken)
    {
        var product = await _catalogDbContext.Products
            .SingleOrDefaultAsync(product => product.Id == productId, cancellationToken);
        if (product == null)
        {
            return null;
        }
        
        var details = await _catalogDbContext.ProductDetails
            .SingleOrDefaultAsync(details => details.ProductId == productId, cancellationToken);
        if (details == null)
        {
            return null;
        }
        var availability = await _catalogDbContext.Availabilities
            .SingleOrDefaultAsync(availability => availability.ProductId == productId, cancellationToken);
        if (availability == null)
        {
            return null;
        }

        return new GetProductByIdResult
        {
            ProductId = product.Id,
            Title = product.Title,
            Description = product.Description,
            Category = product.Category,
            Size = product.Size,
            PriceMinor = product.PriceMinor,
            Brand = details.Brand,
            Condition = details.Condition,
            Status = availability.Status,
            ImageId = details.ImageId
        };
    }
}
