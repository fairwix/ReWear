namespace CatalogService.Application.Reservations;

public interface IReservationService
{
    Task<ReservationResult> ReserveAsync(Guid orderId, Guid[] productIds, CancellationToken cancellationToken);
    Task<ReservationResult> CompleteAsync(Guid orderId, CancellationToken cancellationToken);
    Task<ReservationResult> ReleaseAsync(Guid orderId, CancellationToken cancellationToken);
}
