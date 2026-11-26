namespace CatalogService.Domain.Products;

public class ProductDetails
{
    public Guid ProductId { get; }
    public string Brand { get; }
    public string Condition { get; }
    public Guid? ImageId { get; }

    public ProductDetails(Guid productId, string brand, string condition, Guid? imageId)
    {
        if (productId == Guid.Empty)
        {
            throw new ArgumentException("неверный productid", nameof(productId));
        }

        if (string.IsNullOrWhiteSpace(brand))
        {
            throw new ArgumentException("неверный бренд", nameof(brand));
        }

        if (string.IsNullOrWhiteSpace(condition))
        {
            throw new ArgumentException("ошибка в состоянии одежды", nameof(condition));
        }

        ProductId = productId;
        Brand = brand;
        Condition = condition;
        ImageId = imageId;
    }
}
