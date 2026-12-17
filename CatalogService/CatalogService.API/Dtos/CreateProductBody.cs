using System.Text.Json.Serialization;

namespace CatalogService.API.Dtos;

public class CreateProductBody
{
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required string Category { get; init; }
    public required string Size { get; init; }
    public required string Brand { get; init; }
    public required string Condition { get; init; }

    [JsonPropertyName("price_minor")]
    public long? PriceMinor { get; init; }

    [JsonPropertyName("priceMinor")]
    public long? LegacyPriceMinor { get; init; }
}
