using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using RabbitMQ.Client;

namespace ReWear;

public static class Outbox
{
    public const string Schema = """
        CREATE TABLE IF NOT EXISTS outbox_events (
            event_id uuid PRIMARY KEY, aggregate_id uuid NOT NULL, event_type text NOT NULL,
            payload jsonb NOT NULL, created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            published_at timestamptz, attempts integer NOT NULL DEFAULT 0
        );
        ALTER TABLE outbox_events ADD COLUMN IF NOT EXISTS position bigint GENERATED ALWAYS AS IDENTITY;
        ALTER TABLE outbox_events ADD COLUMN IF NOT EXISTS traceparent text;
        CREATE INDEX IF NOT EXISTS outbox_unsent ON outbox_events(position) WHERE published_at IS NULL;
        CREATE OR REPLACE FUNCTION notify_event() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            PERFORM pg_notify('outbox', NEW.event_id::text);
            RETURN NEW;
        END $$;
        CREATE OR REPLACE TRIGGER outbox_wakeup AFTER INSERT ON outbox_events
          FOR EACH ROW EXECUTE FUNCTION notify_event();
        """;

    public static async Task Enqueue(this NpgsqlConnection db, Guid aggregate, string type, Guid? user,
        object payload, Guid? eventId = null)
    {
        var id = eventId ?? Guid.NewGuid();
        var body = JsonSerializer.Serialize(new
        {
            event_id = id, aggregate_id = aggregate, user_id = user, event_type = type,
            occurred_at = DateTime.UtcNow, schema_version = 1, payload
        }, Hosting.Json);
        await db.ExecuteAsync("""
            INSERT INTO outbox_events (event_id, aggregate_id, event_type, payload, created_at, attempts, traceparent)
            VALUES (@id, @aggregate, @type, CAST(@body AS jsonb), clock_timestamp(), 0, @trace)
            """, new { id, aggregate, type, body, trace = Activity.Current?.Id });
    }
}

public abstract class BrokerWorker(ILogger log) : BackgroundService
{
    protected abstract Task Run(IConnection broker, CancellationToken ct);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory
        {
            Uri = new Uri(Hosting.Required("RABBITMQ_URL")),
            AutomaticRecoveryEnabled = false,
            RequestedHeartbeat = TimeSpan.FromSeconds(10)
        };
        var delay = 1;
        while (!stoppingToken.IsCancellationRequested)
        {
            var start = Stopwatch.GetTimestamp();
            try
            {
                await using var broker = await factory.CreateConnectionAsync(stoppingToken);
                await Run(broker, stoppingToken);
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogWarning("Restarting broker session after {Failure}", e.GetType().Name);
            }
            if (Stopwatch.GetElapsedTime(start).TotalSeconds > 30) delay = 1;
            await Task.Delay(TimeSpan.FromSeconds(delay + Random.Shared.NextDouble()), stoppingToken);
            delay = Math.Min(29, delay * 2);
        }
    }
}

public sealed class OutboxPublisher(NpgsqlDataSource data, ILogger<OutboxPublisher> log) : BrokerWorker(log)
{
    private static readonly Histogram<double> Latency = new Meter("ReWear").CreateHistogram<double>("outbox.delay", "s");
    private static string Route(string type) => type switch
    {
        "ProductAvailabilityChanged" => "catalog.availability_changed",
        "CartItemAdded" => "cart.item_added",
        "CartItemAvailabilityChanged" => "cart.item_availability_changed",
        "OrderReserved" => "order.reserved",
        "OrderConfirmed" => "order.confirmed",
        "OrderCancelled" => "order.cancelled",
        _ => throw new InvalidDataException()
    };

    protected override async Task Run(IConnection broker, CancellationToken stop)
    {
        using var session = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var ct = session.Token;
        await using var channel = await broker.CreateChannelAsync(new CreateChannelOptions(true, true), ct);
        channel.ChannelShutdownAsync += (_, _) => session.CancelAsync();
        await channel.ExchangeDeclareAsync("shop.events", "topic", durable: true, cancellationToken: ct);
        await using var listen = await data.OpenConnectionAsync(ct);
        bool pending = false;
        listen.Notification += (_, _) => pending = true;
        await listen.ExecuteAsync("LISTEN outbox");
        // LISTEN commits before the initial drain. No timer scans for new events.
        do
        {
            pending = false;
            while (await PublishNext(listen, channel, ct)) { }
            if (!pending) await listen.WaitAsync(ct);
        } while (!ct.IsCancellationRequested);
    }

    private async Task<bool> PublishNext(NpgsqlConnection db, IChannel channel, CancellationToken ct)
    {
        await using var tx = await db.BeginTransactionAsync(ct);
        var item = await db.QuerySingleOrDefaultAsync<Pending>("""
            UPDATE outbox_events SET attempts=attempts+1 WHERE event_id=(
                SELECT event_id FROM outbox_events WHERE published_at IS NULL ORDER BY position
                LIMIT 1 FOR UPDATE
            ) RETURNING event_id,event_type,(payload-'traceparent')::text AS payload,
            coalesce(traceparent,payload->>'traceparent') AS traceparent,created_at
            """);
        if (item == null) return false;
        ActivityContext.TryParse(item.Traceparent, null, out var parent);
        using var span = Hosting.Traces.StartActivity(item.EventType, ActivityKind.Producer, parent);
        var properties = new BasicProperties
        {
            Persistent = true, ContentType = "application/json", MessageId = item.EventId.ToString(),
            Headers = new Dictionary<string, object?> { ["traceparent"] = span?.Id ?? item.Traceparent ?? "" }
        };
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            await channel.BasicPublishAsync("shop.events", Route(item.EventType), mandatory: true, properties,
                Encoding.UTF8.GetBytes(item.Payload), timeout.Token);
        }
        catch
        {
            await tx.CommitAsync(CancellationToken.None); // count the failed attempt, keep the event pending
            throw;
        }
        await db.ExecuteAsync("UPDATE outbox_events SET published_at=clock_timestamp() WHERE event_id=@EventId", item);
        await tx.CommitAsync(ct);
        Latency.Record((DateTime.UtcNow - item.CreatedAt).TotalSeconds);
        log.LogInformation("Published {EventType} {EventId}", item.EventType, item.EventId);
        return true;
    }

    private record Pending(Guid EventId, string EventType, string Payload, string? Traceparent, DateTime CreatedAt);
}
