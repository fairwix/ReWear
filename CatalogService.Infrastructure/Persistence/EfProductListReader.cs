using CatalogService.Application.Products.GetProducts;
using CatalogService.Domain.Catalog;
using Microsoft.EntityFrameworkCore;

namespace CatalogService.Infrastructure.Persistence;

public class EfProductListReader : IProductListReader
{
    private readonly CatalogDbContext _context;

    public EfProductListReader(CatalogDbContext context)
    {
        _context = context;
    }

    public async Task<SearchPreset?> GetPresetAsync(
        Guid presetId,
        CancellationToken cancellationToken)
    {
        var preset = await _context.SearchPresets
            .SingleOrDefaultAsync(preset => preset.Id == presetId, cancellationToken);
        return preset;
    }

    public async Task<GetProductsResult> GetProductsAsync(GetProductsRequest request, CancellationToken cancellationToken)
    {
        var query = _context.Products.AsQueryable();
        if (!string.IsNullOrWhiteSpace(request.Category))
        {
            query = query.Where(product => product.Category == request.Category);
        }
        if (request.MinPriceMinor is long minPrice)
        {
            query = query.Where(product => product.PriceMinor >= minPrice);
        }

        if (request.MaxPriceMinor is long maxPrice)
        {
            query = query.Where(product => product.PriceMinor <= maxPrice);
        }
        
        if (!string.IsNullOrWhiteSpace(request.Size))
        {
            query = query.Where(product => product.Size == request.Size);
        }

        var productsWithAvailability = query.Join(
            _context.Availabilities,
            product => product.Id,
            availability => availability.ProductId,
            (product, availability) => new
            {
                Product = product,
                availability.Status
            });

        var total = await productsWithAvailability.CountAsync(cancellationToken);
        var offset = (request.Page - 1L) * request.PageSize;
        List<ProductListItem> items = [];

        if (offset < total)
        {
            var orderedProducts = request.Sort == ProductSort.PriceDescending
                ? productsWithAvailability.OrderByDescending(item => item.Product.PriceMinor)
                : productsWithAvailability.OrderBy(item => item.Product.PriceMinor);
            
            items = await orderedProducts
                .ThenBy(item => item.Product.Id)
                .Skip((int)offset)
                .Take(request.PageSize)
                .Select(item => new ProductListItem
                {
                    ProductId = item.Product.Id,
                    Title = item.Product.Title,
                    PriceMinor = item.Product.PriceMinor,
                    Size = item.Product.Size,
                    Status = item.Status,
                    ImageId = _context.ProductDetails
                        .Where(details => details.ProductId == item.Product.Id)
                        .Select(details => details.ImageId)
                        .FirstOrDefault()
                })
                .ToListAsync(cancellationToken);
        }

        return new GetProductsResult
        {
            Items = items,
            Page = request.Page,
            Total = total
        };
    }
}
