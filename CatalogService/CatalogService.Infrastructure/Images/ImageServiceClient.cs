using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CatalogService.Application.Products.UpdateProduct;

namespace CatalogService.Infrastructure.Images;

public class ImageServiceClient : IProductImageChecker
{
    private readonly HttpClient _httpClient;

    public ImageServiceClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<ProductImageCheckResult> CheckAsync(Guid imageId, CancellationToken cancellationToken)
    {
        if (_httpClient.BaseAddress is null)
        {
            return ProductImageCheckResult.ServiceUnavailable;
        }

        try
        {
            using var response = await _httpClient.GetAsync($"/internal/images/{imageId:D}", cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return ProductImageCheckResult.NotReady;
            }

            if (response.StatusCode != HttpStatusCode.OK)
            {
                return ProductImageCheckResult.ServiceUnavailable;
            }

            var image = await response.Content.ReadFromJsonAsync<ImageMetadata>(cancellationToken);
            if (image is null || image.Id != imageId || string.IsNullOrWhiteSpace(image.Status))
            {
                return ProductImageCheckResult.ServiceUnavailable;
            }

            return image.Status == "READY" ? ProductImageCheckResult.Ready : ProductImageCheckResult.NotReady;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ProductImageCheckResult.ServiceUnavailable;
        }
        catch (HttpRequestException)
        {
            return ProductImageCheckResult.ServiceUnavailable;
        }
        catch (JsonException)
        {
            return ProductImageCheckResult.ServiceUnavailable;
        }
        catch (NotSupportedException)
        {
            return ProductImageCheckResult.ServiceUnavailable;
        }
    }

    private sealed record ImageMetadata(Guid Id, string? Status);
}
