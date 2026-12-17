using CatalogService.API.Authentication;
using CatalogService.API.Dtos;
using CatalogService.Application.Reservations;
using CatalogService.Domain.Catalog;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CatalogService.API.Controllers;

[ApiController]
[Route("internal/reservations")]
[Authorize(AuthenticationSchemes = InternalServiceKeyAuthenticationHandler.OrderScheme)]
[ProducesResponseType(typeof(void), StatusCodes.Status401Unauthorized)]
public class InternalReservationsController(IReservationService reservations) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType(typeof(ReserveProductsResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ReserveProductsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> ReserveAsync(ReserveProductsBody body, CancellationToken cancellationToken)
    {
        var result = await reservations.ReserveAsync(body.OrderId, body.ProductIds ?? [], cancellationToken);
        if (result.Reservation is not { } reservation)
        {
            return MapFailure(result.Outcome);
        }

        var items = reservation.Items.OrderBy(item => item.ProductId)
            .Select(item => new ReservationItemResponse(item.ProductId, item.TitleSnapshot, item.PriceMinor))
            .ToArray();
        var response = new ReserveProductsResponse(reservation.OrderId, reservation.State.ToString().ToUpperInvariant(),
            items, items.Sum(item => item.PriceMinor), CatalogCurrency.Code);

        return result.Outcome == ReservationOutcome.Created
            ? StatusCode(StatusCodes.Status201Created, response)
            : Ok(response);
    }

    [HttpPost("{order_id:guid}/complete")]
    [ProducesResponseType(typeof(ReservationStateResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CompleteAsync(
        [FromRoute(Name = "order_id")] Guid orderId, CancellationToken cancellationToken)
    {
        if (orderId == Guid.Empty)
        {
            return BadRequest();
        }

        return MapState(await reservations.CompleteAsync(orderId, cancellationToken));
    }

    [HttpDelete("{order_id:guid}")]
    [ProducesResponseType(typeof(ReservationStateResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ReleaseAsync(
        [FromRoute(Name = "order_id")] Guid orderId, CancellationToken cancellationToken)
    {
        if (orderId == Guid.Empty)
        {
            return BadRequest();
        }

        return MapState(await reservations.ReleaseAsync(orderId, cancellationToken));
    }

    private IActionResult MapState(ReservationResult result)
        => result.Reservation is { } reservation
            ? Ok(new ReservationStateResponse(reservation.OrderId, reservation.State.ToString().ToUpperInvariant()))
            : MapFailure(result.Outcome);

    private IActionResult MapFailure(ReservationOutcome outcome) => outcome switch
    {
        ReservationOutcome.NotFound => NotFound(),
        ReservationOutcome.Conflict => Conflict(),
        ReservationOutcome.InvalidProducts => Problem(statusCode: StatusCodes.Status422UnprocessableEntity,
            title: "Неверный состав резерва."),
        _ => throw new InvalidOperationException($"Неожиданный результат операции с резервом: {outcome}")
    };
}
