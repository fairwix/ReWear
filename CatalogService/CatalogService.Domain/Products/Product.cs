
namespace CatalogService.Domain.Products;

public class Product
{
    public Guid Id { get; }
    public string Title { get; }
    public string Category { get; }
    public string Size { get; }
    public long PriceMinor { get; }
    public string Description { get; }

    public Product(Guid id, string title, string category, string size, string description, long priceMinor)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Идентификатор товара не может быть пустым", nameof(id));
        }
        if (priceMinor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(priceMinor));
        }
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new ArgumentException("некорректное название", nameof(title));
        }
        if (string.IsNullOrWhiteSpace(category))
        {
            throw new ArgumentException("некорректная категория", nameof(category));
        }
        if (string.IsNullOrWhiteSpace(size))
        {
            throw new ArgumentException("некорректный размер", nameof(size));
        }
        Id = id;
        Title = title;
        Category = category;
        Size = size;
        PriceMinor = priceMinor;
        Description = description;
    }

}
