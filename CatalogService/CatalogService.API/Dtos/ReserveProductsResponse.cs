using System.Text.Json.Serialization;

namespace CatalogService.API.Dtos;

public record ReserveProductsResponse(
    [property: JsonPropertyName("order_id")] Guid OrderId,
    string State,
    IReadOnlyList<ReservationItemResponse> Items,
    [property: JsonPropertyName("total_minor")] long TotalMinor,
    string Currency);

public record ReservationItemResponse(
    [property: JsonPropertyName("product_id")] Guid ProductId,
    string Title,
    [property: JsonPropertyName("price_minor")] long PriceMinor);
