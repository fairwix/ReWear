namespace CatalogService.Domain.Catalog;

public class SearchPreset
{
    public Guid Id { get; }
    public Guid PageId { get; }
    public string Title { get; }
    public SearchPresetFilters Filters { get; }
    public ProductSort Sort { get; }
    public int Position { get; }

    public SearchPreset(Guid id, Guid pageId, string title, SearchPresetFilters filters, ProductSort sort, int position)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Идентификатор пресета не может быть пустым", nameof(id));
        }

        if (pageId == Guid.Empty)
        {
            throw new ArgumentException("Идентификатор страницы не может быть пустым", nameof(pageId));
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            throw new ArgumentException("Название пресета не может быть пустым", nameof(title));
        }

        ArgumentNullException.ThrowIfNull(filters);

        if (!Enum.IsDefined(sort))
        {
            throw new ArgumentOutOfRangeException(nameof(sort), sort, "Неизвестный порядок сортировки");
        }

        if (position < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(position), position, "Позиция пресета не может быть отрицательной");
        }

        Id = id;
        PageId = pageId;
        Title = title;
        Filters = filters;
        Sort = sort;
        Position = position;
    }
}
