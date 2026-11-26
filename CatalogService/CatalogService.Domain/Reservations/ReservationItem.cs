namespace CatalogService.Domain.Reservations;

public class ReservationItem
{
    public Guid OrderId { get; }
    public Guid ProductId { get; }
    public string TitleSnapshot { get; }
    public long PriceMinor { get; }

    public ReservationItem(Guid orderId, Guid productId, string titleSnapshot, long priceMinor)
    {
        if (orderId == Guid.Empty)
        {
            throw new ArgumentException("Идентификатор заказа не может быть пустым.", nameof(orderId));
        }

        if (productId == Guid.Empty)
        {
            throw new ArgumentException("Идентификатор товара не может быть пустым.", nameof(productId));
        }

        if (string.IsNullOrWhiteSpace(titleSnapshot))
        {
            throw new ArgumentException("Название товара не может быть пустым.", nameof(titleSnapshot));
        }

        if (priceMinor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(priceMinor), priceMinor, "Цена должна быть больше нуля.");
        }

        OrderId = orderId;
        ProductId = productId;
        TitleSnapshot = titleSnapshot;
        PriceMinor = priceMinor;
    }
}
