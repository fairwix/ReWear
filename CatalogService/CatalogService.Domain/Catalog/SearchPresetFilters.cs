namespace CatalogService.Domain.Catalog;

public class SearchPresetFilters
{
    public string? Category { get; }
    public string? Size { get; }
    public long? MinPriceMinor { get; }
    public long? MaxPriceMinor { get; }

    public SearchPresetFilters(
        string? category = null,
        string? size = null,
        long? minPriceMinor = null,
        long? maxPriceMinor = null)
    {
        if (category is not null && string.IsNullOrWhiteSpace(category))
        {
            throw new ArgumentException("Категория не может быть пустой", nameof(category));
        }

        if (size is not null && string.IsNullOrWhiteSpace(size))
        {
            throw new ArgumentException("Размер не может быть пустым", nameof(size));
        }

        if (minPriceMinor < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(minPriceMinor), "Минимальная цена не может быть отрицательной");
        }

        if (maxPriceMinor < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxPriceMinor), "Максимальная цена не может быть отрицательной");
        }

        if (minPriceMinor > maxPriceMinor)
        {
            throw new ArgumentException("Минимальная цена не может превышать максимальную", nameof(minPriceMinor));
        }

        Category = category;
        Size = size;
        MinPriceMinor = minPriceMinor;
        MaxPriceMinor = maxPriceMinor;
    }
}
