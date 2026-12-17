namespace CatalogService.Application.Products.GetProductById;

public interface IProductReader
{
    public Task<GetProductByIdResult?> GetByIdAsync(Guid productId, CancellationToken cancellationToken);
}