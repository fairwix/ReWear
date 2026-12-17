using CatalogService.API.Authentication;
using CatalogService.API.Dtos;
using CatalogService.Application.Products.GetProductsByIds;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CatalogService.API.Controllers;

[ApiController]
[Route("internal/products")]
public class InternalProductsController : ControllerBase
{
    private const int MaxProductIds = 10;
    private readonly GetProductsByIdsHandler _handler;

    public InternalProductsController(GetProductsByIdsHandler handler)
    {
        _handler = handler;
    }

    [HttpGet]
    [Authorize(AuthenticationSchemes = InternalServiceKeyAuthenticationHandler.CartScheme)]
    [ProducesResponseType(typeof(GetProductsByIdsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(void), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetAsync(
        [FromQuery] string? ids,
        CancellationToken cancellationToken)
    {
        var values = ids?.Split(',', MaxProductIds + 1, StringSplitOptions.TrimEntries) ?? [];
        if (values.Length == 0 || values.Length > MaxProductIds)
        {
            ModelState.AddModelError("ids", $"Передайте от 1 до {MaxProductIds} ID через запятую.");
            return ValidationProblem(ModelState);
        }

        var productIds = new Guid[values.Length];
        for (var index = 0; index < values.Length; index++)
        {
            if (!Guid.TryParse(values[index], out var productId) || productId == Guid.Empty)
            {
                ModelState.AddModelError("ids", "Каждый ID должен быть непустым GUID.");
                return ValidationProblem(ModelState);
            }

            productIds[index] = productId;
        }

        var result = await _handler.HandleAsync(productIds, cancellationToken);
        return Ok(new GetProductsByIdsResponse
        {
            Items = result.Items.Select(item => new ProductLookupItemResponse
            {
                ProductId = item.ProductId,
                Title = item.Title,
                PriceMinor = item.PriceMinor,
                Status = item.Status.ToString().ToUpperInvariant()
            }).ToArray(),
            MissingIds = result.MissingIds
        });
    }
}
