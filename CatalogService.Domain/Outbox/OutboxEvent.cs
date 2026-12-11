namespace CatalogService.Domain.Outbox;

public class OutboxEvent
{
    public Guid EventId { get; }
    public Guid AggregateId { get; }
    public string EventType { get; }
    public string Payload { get; }
    
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset? PublishedAt { get; private set; }
    public int Attempts { get; private set; }

    public OutboxEvent(Guid eventId, Guid aggregateId, string eventType, string payload, DateTimeOffset createdAt)
    {
        if (eventId == Guid.Empty)
        {
            throw new ArgumentException("Идентификатор не может быть пустым", nameof(eventId));
        }

        if (aggregateId == Guid.Empty)
        {
            throw new ArgumentException("Идентификатор не может быть пустым", nameof(aggregateId));
        }

        if (string.IsNullOrWhiteSpace(eventType))
        {
            throw new ArgumentException("Название типа не может быть пустым", nameof(eventType));
        }
        
        if (string.IsNullOrWhiteSpace(payload))
        {
            throw new ArgumentException("Данные события не могут быть пустыми", nameof(payload));
        }
        
        EventId = eventId;
        AggregateId = aggregateId;
        EventType = eventType;
        Payload = payload;
        CreatedAt = createdAt;
        PublishedAt = null;
        Attempts = 0;
    }

    public void RecordAttempt()
    {
        if (PublishedAt != null)
        {
            throw new InvalidOperationException("событие уже опубликовано");
        }

        Attempts++;
    }

    public void MarkPublished(DateTimeOffset now)
    {
        if (PublishedAt != null)
        {
            return;
        }
        else
        {
            PublishedAt = now;
        }
    }
}