using CatalogService.Application.Products.GetProductsByIds;
using Microsoft.EntityFrameworkCore;

namespace CatalogService.Infrastructure.Persistence;

public class EfProductsByIdsReader : IProductsByIdsReader
{
    private readonly CatalogDbContext _context;

    public EfProductsByIdsReader(CatalogDbContext context)
    {
        _context = context;
    }

    public async Task<GetProductsByIdsResult> GetByIdsAsync(
        IReadOnlyList<Guid> productIds,
        CancellationToken cancellationToken)
    {
        var query = _context.Products
            .Where(product => productIds.Contains(product.Id))
            .Join(
                _context.Availabilities,
                product => product.Id,
                availability => availability.ProductId,
                (product, availability) => new ProductLookupItem
                {
                    ProductId = product.Id,
                    Title = product.Title,
                    PriceMinor = product.PriceMinor,
                    Status = availability.Status
                });

        var items = await query.ToListAsync(cancellationToken);
        var foundIds = items.Select(item => item.ProductId);
        var missingIds = productIds.Except(foundIds).ToArray();

        return new GetProductsByIdsResult
        {
            Items = items,
            MissingIds = missingIds
        };
    }
}
