namespace CatalogService.Application.Products.UpdateProduct;

public class UpdateProductHandler
{
    private readonly IProductUpdater _updater;
    private readonly IProductImageChecker _imageChecker;

    public UpdateProductHandler(IProductUpdater updater, IProductImageChecker imageChecker)
    {
        _updater = updater;
        _imageChecker = imageChecker;
    }

    public async Task<UpdateProductResult> HandleAsync(
        Guid productId,
        UpdateProductRequest request,
        CancellationToken cancellationToken)
    {
        if (request.ImageId is Guid imageId)
        {
            var imageResult = await _imageChecker.CheckAsync(imageId, cancellationToken);
            if (imageResult != ProductImageCheckResult.Ready)
            {
                return imageResult == ProductImageCheckResult.NotReady
                    ? UpdateProductResult.ImageNotReady
                    : UpdateProductResult.ImageServiceUnavailable;
            }
        }

        return await _updater.UpdateAsync(productId, request, cancellationToken);
    }
}
