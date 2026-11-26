namespace CatalogService.Domain.Reservations;

public class Reservation
{
    private const int MaxItemCount = 10;
    private readonly List<ReservationItem> _items = new();

    public Guid OrderId { get; }
    public ReservationState State { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public IReadOnlyList<ReservationItem> Items => _items.AsReadOnly();

    private Reservation()
    {
    }

    public Reservation(Guid orderId, IEnumerable<ReservationItem> items, DateTimeOffset now)
        : this(orderId, now, ReservationState.Active)
    {
        ArgumentNullException.ThrowIfNull(items);

        var reservationItems = items.Take(MaxItemCount + 1).ToArray();
        if (reservationItems.Length is 0 or > MaxItemCount)
        {
            throw new ArgumentException($"В резерве должно быть от 1 до {MaxItemCount} позиций", nameof(items));
        }

        var productIds = new HashSet<Guid>();
        foreach (var item in reservationItems)
        {
            if (item is null || item.OrderId != orderId)
            {
                throw new ArgumentException("Каждая позиция должна принадлежать этому заказу", nameof(items));
            }

            if (!productIds.Add(item.ProductId))
            {
                throw new ArgumentException("Один товар не может повторяться в резерве", nameof(items));
            }
        }

        _items.AddRange(reservationItems);
    }

    private Reservation(Guid orderId, DateTimeOffset now, ReservationState state)
    {
        if (orderId == Guid.Empty)
        {
            throw new ArgumentException("Идентификатор заказа не может быть пустым", nameof(orderId));
        }

        OrderId = orderId;
        State = state;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public static Reservation CreateReleased(Guid orderId, DateTimeOffset now)
    {
        return new Reservation(orderId, now, ReservationState.Released);
    }

    public void Complete(DateTimeOffset now)
    {
        ChangeState(ReservationState.Completed, now);
    }

    public void Release(DateTimeOffset now)
    {
        ChangeState(ReservationState.Released, now);
    }

    private void ChangeState(ReservationState state, DateTimeOffset now)
    {
        if (State == state)
        {
            return;
        }

        if (State != ReservationState.Active)
        {
            throw new InvalidOperationException("Изменить состояние можно только у активного резерва");
        }

        State = state;
        UpdatedAt = now;
    }
}
