using System.Text.Json.Serialization;

namespace CatalogService.API.Dtos;

public record ReservationStateResponse([property: JsonPropertyName("order_id")] Guid OrderId, string State);
