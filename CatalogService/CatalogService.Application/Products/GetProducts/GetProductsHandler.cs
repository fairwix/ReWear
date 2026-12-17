namespace CatalogService.Application.Products.GetProducts;

public class GetProductsHandler
{
    private readonly IProductListReader _reader;

    public GetProductsHandler(IProductListReader reader)
    {
        _reader = reader;
    }

    public async Task<(GetProductsResult? Products, bool HasPresetConflict)> HandleAsync(
        GetProductsRequest request,
        CancellationToken cancellationToken)
    {
        if (request.PresetId is not Guid presetId)
        {
            var products = await _reader.GetProductsAsync(request, cancellationToken);
            return (Products: products, HasPresetConflict: false);
        }

        var preset = await _reader.GetPresetAsync(presetId, cancellationToken);
        if (preset is null || (request.PageId is Guid pageId && preset.PageId != pageId))
        {
            return (Products: null, HasPresetConflict: false);
        }

        var filters = preset.Filters;
        var hasConflict =
            (!string.IsNullOrWhiteSpace(request.Category) && request.Category != filters.Category) ||
            (!string.IsNullOrWhiteSpace(request.Size) && request.Size != filters.Size) ||
            (request.MinPriceMinor.HasValue && request.MinPriceMinor != filters.MinPriceMinor) ||
            (request.MaxPriceMinor.HasValue && request.MaxPriceMinor != filters.MaxPriceMinor) ||
            (request.Sort.HasValue && request.Sort != preset.Sort);

        if (hasConflict)
        {
            return (Products: null, HasPresetConflict: true);
        }

        var presetRequest = new GetProductsRequest(request.Page, request.PageSize, filters.Category)
        {
            Size = filters.Size,
            MinPriceMinor = filters.MinPriceMinor,
            MaxPriceMinor = filters.MaxPriceMinor,
            Sort = preset.Sort
        };

        var presetProducts = await _reader.GetProductsAsync(presetRequest, cancellationToken);
        return (Products: presetProducts, HasPresetConflict: false);
    }
}
