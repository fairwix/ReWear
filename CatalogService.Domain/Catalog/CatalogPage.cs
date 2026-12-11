namespace CatalogService.Domain.Catalog;

public class CatalogPage
{
    public Guid Id { get; }
    public string Slug { get; }
    public string Title { get; }

    public CatalogPage(Guid id, string slug, string title)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Идентификатор страницы не может быть пустым", nameof(id));
        }
        
        if (string.IsNullOrWhiteSpace(slug))
        {
            throw new ArgumentException("неверное значение", nameof(slug));
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            throw new ArgumentException("неверное название", nameof(title));
        }
        Id = id;
        Slug = slug;
        Title = title;
    }
}