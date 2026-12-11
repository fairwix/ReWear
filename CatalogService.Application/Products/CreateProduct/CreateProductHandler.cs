using CatalogService.Domain.Products;

namespace CatalogService.Application.Products.CreateProduct;

public class CreateProductHandler
{
    private readonly IProductWriter _writer;
    public CreateProductHandler(IProductWriter writer)
    {
         _writer = writer;
    }

    public async Task<CreateProductResult> HandleAsync(CreateProductRequest request, CancellationToken cancellationToken)
    {
        Guid productID = Guid.NewGuid();
        Product product = 
            new Product(productID, request.Title, request.Category, request.Size, request.Description, request.PriceMinor);
        ProductDetails productDetails = 
            new ProductDetails(productID, request.Brand, request.Condition, null);
        Availability availability = 
            new Availability(productID, DateTimeOffset.UtcNow);
        await _writer.CreateAsync(product, productDetails, availability, cancellationToken);
        return new CreateProductResult()
        {
            ProductId = productID, 
            Status = availability.Status
        };
    }
}