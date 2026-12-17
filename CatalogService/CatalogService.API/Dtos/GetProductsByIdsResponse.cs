using System.Text.Json.Serialization;

namespace CatalogService.API.Dtos;

public class GetProductsByIdsResponse
{
    public required IReadOnlyList<ProductLookupItemResponse> Items { get; init; }

    [JsonPropertyName("missing_ids")]
    public required IReadOnlyList<Guid> MissingIds { get; init; }
}
