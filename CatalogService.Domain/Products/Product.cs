
namespace CatalogService.Domain.Products;

public class Product
{
    public Guid Id { get; }
    public string Title { get; private set; }
    public string Category { get; private set;}
    public string Size { get; private set;}
    public long PriceMinor { get; private set;}
    public string Description { get; private set;}
    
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

    public void Update(string title, string category, string size, string description, long priceMinor)
    {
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
        
        if (priceMinor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(priceMinor));
        }

        Title = title;
        Category = category;
        Size = size;
        Description = description;
        PriceMinor = priceMinor;
    }
}