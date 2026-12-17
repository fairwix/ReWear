using CatalogService.API.Dtos;
using CatalogService.Application.Products.GetProductById;
using CatalogService.Application.Products.GetProducts;
using CatalogService.Domain.Catalog;
using Microsoft.AspNetCore.Mvc;
using CatalogService.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CatalogService.API.Controllers;

[ApiController]
[Route("api/products")]
public class ProductsController : ControllerBase
{
    private readonly GetProductByIdHandler _handler;
    private readonly GetProductsHandler _getProductsHandler;

    public ProductsController(GetProductByIdHandler handler, GetProductsHandler getProductsHandler)
    {
        _handler = handler;
        _getProductsHandler = getProductsHandler;
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(GetProductByIdResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetProductByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var result = await _handler.HandleAsync(id, cancellationToken);
        if (result == null)
        {
            return NotFound();
        }

        var response = new GetProductByIdResponse
        {
            ProductId = result.ProductId,
            Title = result.Title,
            Description = result.Description,
            Category = result.Category,
            Size = result.Size,
            Brand = result.Brand,
            Condition = result.Condition,
            PriceMinor = result.PriceMinor,
            Status = result.Status.ToString().ToUpperInvariant(),
            Currency = CatalogCurrency.Code,
            ImageUrl = result.ImageId is Guid imageId ? $"/media/images/{imageId}" : null
        };

        return Ok(response);
    }

    [HttpGet]
    [ProducesResponseType(typeof(GetProductsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> GetProductsAsync(
        CancellationToken cancellationToken,
        [FromServices] PageCache cache, [FromServices] CatalogDbContext db,
        [FromQuery] int page = 1,
        [FromQuery(Name = "page_size")] int pageSize = 20,
        [FromQuery] string? category = null,
        [FromQuery] string? size = null,
        [FromQuery(Name = "min_price_minor")] long? minPriceMinor = null,
        [FromQuery(Name = "max_price_minor")] long? maxPriceMinor = null,
        [FromQuery] string? sort = null,
        [FromQuery(Name = "page_id")] Guid? pageId = null,
        [FromQuery(Name = "preset_id")] Guid? presetId = null)
    {
        if (page < 1)
        {
            ModelState.AddModelError("page", "Номер страницы должен быть не меньше 1");
        }

        if (pageSize < 1 || pageSize > 20)
        {
            ModelState.AddModelError("page_size", "Размер страницы должен быть от 1 до 20");
        }

        if (minPriceMinor < 0)
        {
            ModelState.AddModelError("min_price_minor", "Минимальная цена не может быть отрицательной.");
        }

        if (maxPriceMinor < 0)
        {
            ModelState.AddModelError("max_price_minor", "Максимальная цена не может быть отрицательной.");
        }

        if (minPriceMinor > maxPriceMinor)
        {
            ModelState.AddModelError("max_price_minor", "Максимальная цена не может быть меньше минимальной.");
        }

        ProductSort? productSort = null;

        switch (sort)
        {
            case null:
                break;
            case "price_asc":
                productSort = ProductSort.PriceAscending;
                break;
            case "price_desc":
                productSort = ProductSort.PriceDescending;
                break;
            default:
                ModelState.AddModelError("sort", "Укажите price_asc или price_desc.");
                break;
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var request = new GetProductsRequest(page, pageSize, category)
        {
            Size = size,
            MinPriceMinor = minPriceMinor,
            MaxPriceMinor = maxPriceMinor,
            Sort = productSort,
            PageId = pageId,
            PresetId = presetId
        };
        if (pageId.HasValue && !await db.CatalogPages.AnyAsync(p => p.Id == pageId, cancellationToken))
            return NotFound();
        bool common = page == 1 && pageSize == 20 && category == null && size == null &&
            minPriceMinor == null && maxPriceMinor == null && productSort != ProductSort.PriceDescending &&
            pageId == null && presetId == null;
        var cached = common ? await cache.Read(db, cancellationToken) : null;
        var (result, hasPresetConflict) = cached == null
            ? await _getProductsHandler.HandleAsync(request, cancellationToken) : (cached, false);
        if (hasPresetConflict)
        {
            return Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                title: "Параметры запроса конфликтуют с пресетом",
                detail: "Уберите ручные параметры или передайте значения, совпадающие с пресетом.");
        }

        if (result is null)
        {
            return NotFound();
        }

        if (common && cached == null) await cache.Write(result);
        var response = new GetProductsResponse
        {
            Page = result.Page,
            Total = result.Total,
            Items = result.Items.Select(item => new ProductListItemResponse
            {
                ProductId = item.ProductId,
                Title = item.Title,
                PriceMinor = item.PriceMinor,
                Size = item.Size,
                Status = item.Status.ToString().ToUpperInvariant(),
                ImageUrl = item.ImageId is Guid imageId ? $"/media/images/{imageId}" : null
            }).ToList()
        };
        return Ok(response);
    }
}
