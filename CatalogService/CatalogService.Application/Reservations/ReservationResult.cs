using CatalogService.Domain.Reservations;

namespace CatalogService.Application.Reservations;

public enum ReservationOutcome
{
    Created,
    Success,
    NotFound,
    Conflict,
    InvalidProducts
}

public record ReservationResult(ReservationOutcome Outcome, Reservation? Reservation = null);
