using CatalogService.Domain.Catalog;

namespace CatalogService.Application.Catalog.GetCatalogPage;

public class CatalogPresetItem
{
    public Guid Id { get; init; }
    public required string Title { get; init; }
    public required SearchPresetFilters Filters { get; init; }
    public ProductSort Sort { get; init; }
    public int Position { get; init; }
}
