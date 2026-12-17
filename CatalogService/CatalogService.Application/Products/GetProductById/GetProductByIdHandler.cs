namespace CatalogService.Application.Products.GetProductById;

public class GetProductByIdHandler
{
    private readonly IProductReader _reader;

    public GetProductByIdHandler(IProductReader reader)
    {
        _reader = reader;
    }

    public async Task<GetProductByIdResult?> HandleAsync(Guid productId, CancellationToken cancellationToken)
    {
        var result = await _reader.GetByIdAsync(productId, cancellationToken);
        return result;
    }
}