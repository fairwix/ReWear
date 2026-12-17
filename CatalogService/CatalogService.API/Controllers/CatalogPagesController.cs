using CatalogService.API.Dtos;
using CatalogService.Application.Catalog.GetCatalogPage;
using CatalogService.Application.Products.GetProductById;
using CatalogService.Domain.Catalog;
using Microsoft.AspNetCore.Mvc;

namespace CatalogService.API.Controllers;

[ApiController]
[Route("api/catalog/pages")]
public class CatalogPagesController : ControllerBase
{
    private readonly GetCatalogPageHandler _handler;

    public CatalogPagesController(GetCatalogPageHandler handler)
    {
        _handler = handler;
    }

    [HttpGet("{slug}")]
    [ProducesResponseType(typeof(GetCatalogPageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPageAsync(string slug, CancellationToken cancellationToken)
    {
        var result = await _handler.HandleAsync(slug, cancellationToken);
        if (result is null)
        {
           return NotFound();
        }

        var response = new GetCatalogPageResponse
        {
            PageId = result.PageId,
            Title = result.Title,
            Presets = result.Presets.Select(preset => new CatalogPresetResponse
            {
                Id = preset.Id,
                Title = preset.Title,
                Position = preset.Position,
                Sort = preset.Sort == ProductSort.PriceDescending ? "price_desc" : "price_asc",
                Filters = new CatalogPresetFiltersResponse
                {
                    Category = preset.Filters.Category,
                    Size = preset.Filters.Size,
                    MinPriceMinor = preset.Filters.MinPriceMinor,
                    MaxPriceMinor = preset.Filters.MaxPriceMinor,
                }
            }).ToList()
        };
        return Ok(response);
    }
}