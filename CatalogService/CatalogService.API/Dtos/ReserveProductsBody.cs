using System.Text.Json.Serialization;

namespace CatalogService.API.Dtos;

public class ReserveProductsBody
{
    [JsonPropertyName("order_id")]
    public Guid OrderId { get; init; }

    [JsonPropertyName("product_ids")]
    public Guid[]? ProductIds { get; init; }
}
