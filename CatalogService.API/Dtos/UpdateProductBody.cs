using System.Text.Json.Serialization;

namespace CatalogService.API.Dtos;

public class UpdateProductBody
{
    public string? Title { get; init; }
    public string? Category { get; init; }
    public string? Size { get; init; }
    public string? Description { get; init; }
    [JsonPropertyName("price_minor")] public long? PriceMinor { get; init; }
    public string? Brand { get; init; }
    public string? Condition { get; init; }
    [JsonPropertyName("image_id")] public Guid? ImageId { get; init; }
}

