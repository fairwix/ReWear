namespace CatalogService.Application.Products.UpdateProduct;

public enum UpdateProductResult
{
    Updated,
    NotFound,
    Unavailable,
    ImageNotReady,
    ImageServiceUnavailable
}
