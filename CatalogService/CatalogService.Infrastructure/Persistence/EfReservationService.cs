using System.Text.Json;
using CatalogService.Application.Reservations;
using CatalogService.Domain.Outbox;
using CatalogService.Domain.Products;
using CatalogService.Domain.Reservations;
using Microsoft.EntityFrameworkCore;

namespace CatalogService.Infrastructure.Persistence;

public class EfReservationService(CatalogDbContext context) : IReservationService
{
    private const string AvailabilityChanged = "ProductAvailabilityChanged";

    public async Task<ReservationResult> ReserveAsync(
        Guid orderId, Guid[] productIds, CancellationToken cancellationToken)
    {
        if (orderId == Guid.Empty || productIds.Length is < 1 or > Reservation.MaxItemCount ||
            productIds.Contains(Guid.Empty) || productIds.Distinct().Count() != productIds.Length)
        {
            return new(ReservationOutcome.InvalidProducts);
        }

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await LockOrderAsync(orderId, cancellationToken);

        var existing = await FindReservationAsync(orderId, cancellationToken);
        if (existing is not null)
        {
            var sameProducts = productIds.ToHashSet().SetEquals(existing.Items.Select(item => item.ProductId));
            return existing.State != ReservationState.Released && sameProducts
                ? new(ReservationOutcome.Success, existing)
                : new(ReservationOutcome.Conflict);
        }

        var availability = await LockAvailabilityAsync(productIds, cancellationToken);
        var products = await context.Products
            .Where(product => productIds.Contains(product.Id))
            .OrderBy(product => product.Id)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        if (products.Count != productIds.Length)
        {
            return new(ReservationOutcome.InvalidProducts);
        }

        if (availability.Count != productIds.Length || availability.Any(item => item.Status != AvailabilityStatus.Available))
        {
            return new(ReservationOutcome.Conflict);
        }

        var items = new List<ReservationItem>(products.Count);
        long total = 0;
        foreach (var product in products)
        {
            if (product.PriceMinor > long.MaxValue - total)
            {
                return new(ReservationOutcome.InvalidProducts);
            }

            total += product.PriceMinor;
            items.Add(new ReservationItem(orderId, product.Id, product.Title, product.PriceMinor));
        }

        var now = DateTimeOffset.UtcNow;
        var reservation = new Reservation(orderId, items, now);
        context.Reservations.Add(reservation);
        foreach (var item in availability)
        {
            item.Reserve(orderId, now);
            AddAvailabilityEvent(item, now);
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(ReservationOutcome.Created, reservation);
    }

    public Task<ReservationResult> CompleteAsync(Guid orderId, CancellationToken cancellationToken)
        => FinishAsync(orderId, ReservationState.Completed, cancellationToken);

    public Task<ReservationResult> ReleaseAsync(Guid orderId, CancellationToken cancellationToken)
        => FinishAsync(orderId, ReservationState.Released, cancellationToken);

    private async Task<ReservationResult> FinishAsync(
        Guid orderId, ReservationState targetState, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await LockOrderAsync(orderId, cancellationToken);

        var reservation = await FindReservationAsync(orderId, cancellationToken);
        if (reservation is null)
        {
            if (targetState == ReservationState.Completed)
            {
                return new(ReservationOutcome.NotFound);
            }

            reservation = Reservation.CreateReleased(orderId, DateTimeOffset.UtcNow);
            context.Reservations.Add(reservation);
        }
        else
        {
            if (reservation.State == targetState)
            {
                return new(ReservationOutcome.Success, reservation);
            }

            if (reservation.State != ReservationState.Active)
            {
                return new(ReservationOutcome.Conflict);
            }

            var productIds = reservation.Items.Select(item => item.ProductId).ToArray();
            var availability = await LockAvailabilityAsync(productIds, cancellationToken);
            if (availability.Count != productIds.Length ||
                availability.Any(item => item.Status != AvailabilityStatus.Reserved || item.ReservationOrderId != orderId))
            {
                return new(ReservationOutcome.Conflict);
            }

            var now = DateTimeOffset.UtcNow;
            if (targetState == ReservationState.Completed)
            {
                reservation.Complete(now);
                foreach (var item in availability)
                {
                    item.Complete(orderId, now);
                    AddAvailabilityEvent(item, now);
                }
            }
            else
            {
                reservation.Release(now);
                foreach (var item in availability)
                {
                    item.Release(orderId, now);
                    AddAvailabilityEvent(item, now);
                }
            }
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(ReservationOutcome.Success, reservation);
    }

    private Task<int> LockOrderAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var lockKey = $"catalog-reservation:{orderId:D}";
        return context.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", cancellationToken);
    }

    private Task<Reservation?> FindReservationAsync(Guid orderId, CancellationToken cancellationToken)
        => context.Reservations.Include(reservation => reservation.Items)
            .SingleOrDefaultAsync(reservation => reservation.OrderId == orderId, cancellationToken);

    private Task<List<Availability>> LockAvailabilityAsync(Guid[] productIds, CancellationToken cancellationToken)
        => context.Availabilities.FromSql(
                $"SELECT * FROM availability WHERE product_id = ANY ({productIds}) ORDER BY product_id FOR UPDATE")
            .ToListAsync(cancellationToken);

    private void AddAvailabilityEvent(Availability availability, DateTimeOffset now)
    {
        var payload = new
        {
            product_id = availability.ProductId,
            status = availability.Status.ToString().ToUpperInvariant(),
            version = availability.Version
        };
        var id = Guid.NewGuid();
        var envelope = JsonSerializer.Serialize(new
        {
            event_id = id, aggregate_id = availability.ProductId, event_type = AvailabilityChanged,
            schema_version = 1, occurred_at = now, payload, traceparent = System.Diagnostics.Activity.Current?.Id
        });
        context.OutboxEvents.Add(new OutboxEvent(id, availability.ProductId, AvailabilityChanged, envelope, now));
    }
}
