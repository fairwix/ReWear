using System;

namespace CatalogService.Domain.Products;

public class Availability
{
    public AvailabilityStatus Status { get; private set; }
    public Guid ProductId { get; }
    public Guid? ReservationOrderId { get; private set; }
    public long Version { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private Availability()
    {
    }

    public Availability(Guid productId, DateTimeOffset now)
    {
        if (productId == Guid.Empty)
        {
            throw new ArgumentException("Идентификатор товара не может быть пустым.", nameof(productId));
        }

        ProductId = productId;
        Status = AvailabilityStatus.Available;
        ReservationOrderId = null;
        Version = 1;
        UpdatedAt = now;
    }

    public void Reserve(Guid orderId, DateTimeOffset now)
    {
        if (orderId == Guid.Empty)
        {
            throw new ArgumentException("Идентификатор заказа не может быть пустым.", nameof(orderId));
        }

        if (Status != AvailabilityStatus.Available)
        {
            throw new InvalidOperationException("Зарезервировать можно только доступный товар.");
        }

        Status = AvailabilityStatus.Reserved;
        ReservationOrderId = orderId;
        Version++;
        UpdatedAt = now;
    }

    public void Complete(Guid orderId, DateTimeOffset now)
    {
        EnsureReservedBy(orderId);

        Status = AvailabilityStatus.Sold;
        Version++;
        UpdatedAt = now;
    }

    public void Release(Guid orderId, DateTimeOffset now)
    {
        EnsureReservedBy(orderId);

        Status = AvailabilityStatus.Available;
        ReservationOrderId = null;
        Version++;
        UpdatedAt = now;
    }

    private void EnsureReservedBy(Guid orderId)
    {
        if (orderId == Guid.Empty)
        {
            throw new ArgumentException("Идентификатор заказа не может быть пустым.", nameof(orderId));
        }

        if (Status != AvailabilityStatus.Reserved || ReservationOrderId != orderId)
        {
            throw new InvalidOperationException("Товар должен быть зарезервирован этим заказом.");
        }
    }
}
