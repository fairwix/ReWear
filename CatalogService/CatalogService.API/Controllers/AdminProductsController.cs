using CatalogService.API.Dtos;
using CatalogService.Application.Products.CreateProduct;
using CatalogService.Application.Products.UpdateProduct;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;

namespace CatalogService.API.Controllers;

[ApiController]
[Route("api/admin/products")]
public class AdminProductsController : ControllerBase
{
    private readonly PageCache _cache;
    private readonly CreateProductHandler _handler;
    private readonly UpdateProductHandler _updateHandler;

    public AdminProductsController(
        PageCache cache, CreateProductHandler handler,
        UpdateProductHandler updateHandler)
    {
        _cache = cache;
        _handler = handler;
        _updateHandler = updateHandler;
    }

    [HttpPost]
    [Authorize(Roles = "admin")]
    [ProducesResponseType(typeof(CreateProductResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(void), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(void), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> CreateAsync(CreateProductBody body, CancellationToken cancellationToken)
    {
        ValidateOptionalText("title", body.Title);
        ValidateOptionalText("category", body.Category);
        ValidateOptionalText("size", body.Size);
        ValidateOptionalText("brand", body.Brand);
        ValidateOptionalText("condition", body.Condition);

        var price = body.PriceMinor ?? body.LegacyPriceMinor;
        if (price is null or <= 0 or > 100000000000)
        {
            ModelState.AddModelError("price_minor", "Цена должна быть больше нуля.");
        }

        if (body.PriceMinor.HasValue && body.LegacyPriceMinor.HasValue && body.PriceMinor != body.LegacyPriceMinor)
        {
            ModelState.AddModelError("price_minor", "Поля price_minor и priceMinor содержат разные значения.");
        }

        if (price is null || !ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var request = new CreateProductRequest
        {
            Title = body.Title,
            Description = body.Description,
            Category = body.Category,
            Size = body.Size,
            PriceMinor = price.Value,
            Brand = body.Brand,
            Condition = body.Condition
        };

        var result = await _handler.HandleAsync(request, cancellationToken);
        await _cache.Clear();
        var response = new CreateProductResponse()
        {
            ProductId = result.ProductId,
            Status = result.Status.ToString().ToUpperInvariant(),
        };
        return Created($"/api/products/{result.ProductId}", response);
    }

    [HttpPatch("{id:guid}")]
    [Authorize(Roles = "admin")]
    [ProducesResponseType(typeof(UpdateProductResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(void), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(void), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> UpdateAsync(
        Guid id,
        [FromBody] UpdateProductBody body,
        CancellationToken cancellationToken)
    {
        ValidateOptionalText("title", body.Title);
        ValidateOptionalText("category", body.Category);
        ValidateOptionalText("size", body.Size);
        ValidateOptionalText("brand", body.Brand);
        ValidateOptionalText("condition", body.Condition);

        if (body.PriceMinor is <= 0 or > 100000000000)
        {
            ModelState.AddModelError("price_minor", "Цена должна быть больше нуля.");
        }

        if (body.ImageId == Guid.Empty)
        {
            ModelState.AddModelError("image_id", "Идентификатор изображения не может быть пустым.");
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var request = new UpdateProductRequest
        {
            Title = body.Title,
            Category = body.Category,
            Size = body.Size,
            Description = body.Description,
            PriceMinor = body.PriceMinor,
            Brand = body.Brand,
            Condition = body.Condition,
            ImageId = body.ImageId
        };

        var result = await _updateHandler.HandleAsync(id, request, cancellationToken);
        switch (result)
        {
            case UpdateProductResult.Updated:
                await _cache.Clear();
                return Ok(new UpdateProductResponse { ProductId = id });
            case UpdateProductResult.NotFound:
                return NotFound();
            case UpdateProductResult.Unavailable:
                return Conflict();
            case UpdateProductResult.ImageNotReady:
                ModelState.AddModelError("image_id", "Изображение не найдено или ещё не готово.");
                return ValidationProblem(ModelState);
            case UpdateProductResult.ImageServiceUnavailable:
                return Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                    title: "Сервис изображений недоступен.");
            default:
                throw new ArgumentOutOfRangeException(nameof(result), result, "Неизвестный результат обновления.");
        }
    }

    private void ValidateOptionalText(string field, string? value)
    {
        if (value is not null && string.IsNullOrWhiteSpace(value))
        {
            ModelState.AddModelError(field, "Поле должно содержать текст.");
        }
    }
}
