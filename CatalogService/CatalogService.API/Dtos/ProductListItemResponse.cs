using System.Text.Json.Serialization;

namespace CatalogService.API.Dtos;

public class ProductListItemResponse
{
    [JsonPropertyName("id")]
    public Guid ProductId { get; init; }
    public required string Title { get; init; }
    [JsonPropertyName("price_minor")]
    public long PriceMinor { get; init; }
    public required string Size { get; init; }
    public required string Status { get; init; }

    [JsonPropertyName("image_url")]
    public string? ImageUrl { get; init; }
}
