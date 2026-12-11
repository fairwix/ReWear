namespace CatalogService.Application.Catalog.GetCatalogPage;

public class GetCatalogPageResult
{
    public Guid PageId { get; init; }
    public required string Title { get; init; }
    public required IReadOnlyList<CatalogPresetItem> Presets { get; init; }
}
