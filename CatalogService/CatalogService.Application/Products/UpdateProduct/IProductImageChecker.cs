namespace CatalogService.Application.Products.UpdateProduct;

public interface IProductImageChecker
{
    Task<ProductImageCheckResult> CheckAsync(Guid imageId, CancellationToken cancellationToken);
}

public enum ProductImageCheckResult
{
    Ready,
    NotReady,
    ServiceUnavailable
}
