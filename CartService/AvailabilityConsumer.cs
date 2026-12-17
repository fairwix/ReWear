using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dapper;
using Npgsql;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using ReWear;

sealed class AvailabilityConsumer(NpgsqlDataSource data, ILogger<AvailabilityConsumer> log) : BrokerWorker(log)
{
    private record Change(Guid ProductId, string Status, long Version);
    private record Message(Guid EventId, string EventType, int SchemaVersion, Guid AggregateId, Change Payload);
    private record Owner(Guid UserId, Guid ItemId);

    protected override async Task Run(IConnection broker, CancellationToken ct)
    {
        await using var channel = await broker.CreateChannelAsync(cancellationToken: ct);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        channel.ChannelShutdownAsync += (_, _) => { done.TrySetResult(); return Task.CompletedTask; };
        await channel.ExchangeDeclareAsync("shop.events", "topic", durable: true, cancellationToken: ct);
        await channel.QueueDeclareAsync("cart.dead", true, false, false, cancellationToken: ct);
        await channel.QueueDeclareAsync("cart.availability", true, false, false,
            new Dictionary<string, object?> { ["x-dead-letter-exchange"] = "", ["x-dead-letter-routing-key"] = "cart.dead" },
            cancellationToken: ct);
        await channel.QueueBindAsync("cart.availability", "shop.events", "catalog.availability_changed", cancellationToken: ct);
        await channel.BasicQosAsync(0, 1, false, ct);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            try
            {
                if (await Process(delivery, ct)) await channel.BasicAckAsync(delivery.DeliveryTag, false, ct);
                else await channel.BasicRejectAsync(delivery.DeliveryTag, false, ct);
            }
            catch (Exception e) { done.TrySetException(e); } // close channel, redeliver on reconnect
        };
        consumer.UnregisteredAsync += (_, _) => { done.TrySetResult(); return Task.CompletedTask; };
        await channel.BasicConsumeAsync("cart.availability", false, consumer, ct);
        await done.Task.WaitAsync(ct);
    }

    private async Task<bool> Process(BasicDeliverEventArgs delivery, CancellationToken ct)
    {
        Message? evt;
        try { evt = JsonSerializer.Deserialize<Message>(delivery.Body.Span, Hosting.Json); }
        catch (JsonException) { return false; }
        if (evt is not { SchemaVersion: 1, EventType: "ProductAvailabilityChanged", Payload: { Version: >0 } change }
            || evt.EventId == Guid.Empty || change.ProductId == Guid.Empty || evt.AggregateId != change.ProductId
            || change.Status is not ("AVAILABLE" or "RESERVED" or "SOLD")) return false;

        ActivityContext parent = default;
        if (delivery.BasicProperties.Headers?.TryGetValue("traceparent", out var raw) == true && raw is byte[] bytes)
            ActivityContext.TryParse(Encoding.UTF8.GetString(bytes), null, out parent);
        using var span = Hosting.Traces.StartActivity("cart.availability", ActivityKind.Consumer, parent);
        await using var db = await data.OpenConnectionAsync(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        var accepted = await db.ExecuteAsync("""
            INSERT INTO product_availability(product_id,status,version) VALUES (@ProductId,@Status,@Version)
            ON CONFLICT(product_id) DO UPDATE SET status=EXCLUDED.status, version=EXCLUDED.version, updated_at=now()
            WHERE product_availability.version < EXCLUDED.version
            """, change);
        if (accepted > 0)
        {
            var owners = await db.QueryAsync<Owner>("""
                SELECT c.user_id, i.id AS item_id FROM cart_items i JOIN carts c ON c.id=i.cart_id
                WHERE i.product_id=@ProductId
                """, change);
            foreach (var owner in owners)
            {
                var hash = SHA256.HashData([..evt.EventId.ToByteArray(), ..owner.ItemId.ToByteArray()]);
                await db.Enqueue(owner.ItemId, "CartItemAvailabilityChanged", owner.UserId, new
                {
                    change.ProductId, change.Status, change.Version, source_event_id = evt.EventId
                }, new Guid(hash.AsSpan(0,16)));
            }
        }
        await tx.CommitAsync(ct);
        return true;
    }
}
