using CatalogService.Application.Products.UpdateProduct;
using CatalogService.Domain.Products;
using Microsoft.EntityFrameworkCore;

namespace CatalogService.Infrastructure.Persistence;

public class EfProductUpdater : IProductUpdater
{
    private readonly CatalogDbContext _catalogDbContext;

    public EfProductUpdater(CatalogDbContext catalogDbContext)
    {
        _catalogDbContext = catalogDbContext;
    }

    public async Task<UpdateProductResult> UpdateAsync(
        Guid productId,
        UpdateProductRequest request,
        CancellationToken cancellationToken)
    {
        await using var transaction = await _catalogDbContext.Database
            .BeginTransactionAsync(cancellationToken);

        var availabilityRows = await _catalogDbContext.Availabilities
            .FromSql($"SELECT * FROM availability WHERE product_id = {productId} FOR UPDATE")
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        var availability = availabilityRows.SingleOrDefault();

        var product = await _catalogDbContext.Products
            .SingleOrDefaultAsync(product => product.Id == productId, cancellationToken);
        if (product is null)
        {
            return UpdateProductResult.NotFound;
        }

        if (availability is null || availability.Status != AvailabilityStatus.Available)
        {
            return UpdateProductResult.Unavailable;
        }

        var details = await _catalogDbContext.ProductDetails
            .SingleOrDefaultAsync(details => details.ProductId == productId, cancellationToken);
        if (details is null)
        {
            return UpdateProductResult.Unavailable;
        }

        product.Update(
            request.Title ?? product.Title,
            request.Category ?? product.Category,
            request.Size ?? product.Size,
            request.Description ?? product.Description,
            request.PriceMinor ?? product.PriceMinor);
        details.Update(
            request.Brand ?? details.Brand,
            request.Condition ?? details.Condition,
            request.ImageId ?? details.ImageId);

        await _catalogDbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return UpdateProductResult.Updated;
    }
}
