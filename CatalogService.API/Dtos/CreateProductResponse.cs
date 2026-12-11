using System.Text.Json.Serialization;

namespace CatalogService.API.Dtos;

public class CreateProductResponse
{
    [JsonPropertyName("product_id")] public Guid ProductId { get; init; }

    public required string Status { get; init; }
}
