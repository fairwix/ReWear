using System.Text.Json.Serialization;

namespace CatalogService.API.Dtos;

public class CatalogPresetFiltersResponse
{
    public string? Category { get; init; }
    public string? Size { get; init; }

    [JsonPropertyName("min_price_minor")]
    public long? MinPriceMinor { get; init; }

    [JsonPropertyName("max_price_minor")]
    public long? MaxPriceMinor { get; init; }
}
