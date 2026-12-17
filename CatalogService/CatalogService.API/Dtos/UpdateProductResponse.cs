using System.Text.Json.Serialization;

namespace CatalogService.API.Dtos;

public class UpdateProductResponse
{
    [JsonPropertyName("product_id")]
    public Guid ProductId { get; init; }
}
