using System.Text.Json.Serialization;

namespace CatalogService.API.Dtos;

public class GetCatalogPageResponse
{
    [JsonPropertyName("page_id")]
    public Guid PageId { get; init; }

    public required string Title { get; init; }
    public required IReadOnlyList<CatalogPresetResponse> Presets { get; init; }
}
