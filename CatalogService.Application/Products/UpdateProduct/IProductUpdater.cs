namespace CatalogService.Application.Products.UpdateProduct;

public interface IProductUpdater
{
    public Task<UpdateProductResult> UpdateAsync(
        Guid productId,
        UpdateProductRequest request,
        CancellationToken cancellationToken); 
}