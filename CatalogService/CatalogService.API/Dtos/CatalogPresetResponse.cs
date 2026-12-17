namespace CatalogService.API.Dtos;

public class CatalogPresetResponse
{
    public Guid Id { get; init; }
    public required string Title { get; init; }
    public required CatalogPresetFiltersResponse Filters { get; init; }
    public required string Sort { get; init; }
    public int Position { get; init; }
}
