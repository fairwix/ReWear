using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text.Json;
using Dapper;
using Npgsql;
using ReWear;

sealed class Saga(NpgsqlDataSource data, StoreClient client, ILogger<Saga> log)
{
    private static readonly Counter<long> Outcomes = new Meter("ReWear").CreateCounter<long>("checkout");
    public static readonly string CartUrl = Hosting.Required("CART_URL") + "/internal/carts/";
    private readonly string catalog = Hosting.Required("CATALOG_URL") + "/internal/reservations";
    private record Step(Guid UserId, string Phase, string Selection, long ExpectedTotalMinor, string Result,
        long? TotalMinor, string? Reason);
    private record Reservation(string State, long TotalMinor, Snapshot[] Items);
    private record Result(string State);
    private record Removed(Guid[] RemovedIds);

    public async Task Advance(Guid id, CancellationToken ct)
    {
        try
        {
            await using var db = await data.OpenConnectionAsync(ct);
            while (!ct.IsCancellationRequested)
            {
                // Commit each transition before starting the next remote command.
                await using var tx = await db.BeginTransactionAsync(ct);
                var step = await db.QuerySingleOrDefaultAsync<Step>("""
                    SELECT user_id,phase,selection::text,expected_total_minor,result,total_minor,reason
                    FROM checkouts c JOIN orders o ON o.id=c.order_id JOIN payment_attempts USING(order_id)
                    WHERE c.order_id=@id FOR UPDATE OF c SKIP LOCKED
                    """, new { id });
                if (step == null || step.Phase == "CLEANED") return;
                var selection = JsonSerializer.Deserialize<CartItem[]>(step.Selection)!;
                var next = await Transition(db, id, step, selection, ct);
                await db.ExecuteAsync("UPDATE checkouts SET phase=@next WHERE order_id=@id", new { next, id });
                await tx.CommitAsync(ct);
                if (next == "DONE")
                    Outcomes.Add(1, new KeyValuePair<string,object?>("outcome", step.Reason ?? "CONFIRMED"));
                log.LogInformation("Order {OrderId} {Phase}", id, next);
                if (next == "CLEANED") return;
            }
        }
        catch (Exception e)
        {
            // Timeout is ambiguous. Leave the persisted phase for idempotent retry.
            log.LogWarning("Order {OrderId} awaits recovery after {Failure}", id, e.GetType().Name);
        }
    }

    private async Task<string> Transition(NpgsqlConnection db, Guid id, Step step, CartItem[] selection, CancellationToken ct)
    {
        var user = step.UserId;
        var ids = selection.Select(s => s.ProductId).ToArray();
        switch (step.Phase)
        {
            case "INIT":
                Reservation reserved;
                try
                {
                    reserved = await client.Send<Reservation>(HttpMethod.Post, catalog,
                        new { order_id = id, product_ids = ids }, ct);
                }
                catch (Fault f) when (f.Status is 409 or 422)
                {
                    await db.ExecuteAsync("UPDATE orders SET reason='PRODUCT_UNAVAILABLE' WHERE id=@id", new { id });
                    return "RELEASING";
                }
                if (reserved.State != "ACTIVE" || !ids.ToHashSet().SetEquals(reserved.Items.Select(i => i.ProductId)) ||
                    reserved.Items.Sum(i => i.PriceMinor) != reserved.TotalMinor) throw Fault.Busy();
                await db.ExecuteAsync("""
                    INSERT INTO order_items(order_id,product_id,title_snapshot,price_minor)
                    VALUES(@id,@ProductId,@Title,@PriceMinor)
                    """, reserved.Items.Select(i => new { id, i.ProductId, i.Title, i.PriceMinor }));
                await db.ExecuteAsync("UPDATE orders SET total_minor=@TotalMinor WHERE id=@id", new { id, reserved.TotalMinor });
                await db.Enqueue(id, "OrderReserved", user, new { order_id = id, product_ids = ids, reserved.TotalMinor });
                return "RESERVED";
            case "RESERVED":
                string? reason = step.ExpectedTotalMinor != step.TotalMinor ? "PRICE_CHANGED"
                    : step.Result == "DECLINED" ? "PAYMENT_DECLINED" : null;
                if (reason == null) return "FINALIZING";
                await db.ExecuteAsync("UPDATE orders SET reason=@reason WHERE id=@id", new { id, reason });
                return "RELEASING";
            case "FINALIZING":
                var sale = await client.Send<Result>(HttpMethod.Post, $"{catalog}/{id}/complete", new { }, ct);
                if (sale.State != "COMPLETED") throw Fault.Busy();
                await db.ExecuteAsync("UPDATE orders SET status='CONFIRMED' WHERE id=@id", new { id });
                await db.Enqueue(id, "OrderConfirmed", user, new { order_id = id, step.TotalMinor, currency = "RUB" });
                return "DONE";
            case "RELEASING":
                var release = await client.Send<Result>(HttpMethod.Delete, $"{catalog}/{id}", ct: ct);
                if (release.State != "RELEASED") throw Fault.Busy();
                await db.ExecuteAsync("UPDATE orders SET status='CANCELLED' WHERE id=@id", new { id });
                await db.Enqueue(id, "OrderCancelled", user, new { order_id = id, step.Reason });
                return "DONE";
            case "DONE":
                if (step.Reason == null)
                    await client.Send<Removed>(HttpMethod.Post, CartUrl + user + "/remove-items",
                        new { cart_item_ids = selection.Select(i => i.CartItemId) }, ct);
                return "CLEANED";
            default: throw new InvalidDataException();
        }
    }
}

sealed class Recovery(NpgsqlDataSource data, Saga saga, ILogger<Recovery> log) : BackgroundService
{
    private record Pending(Guid OrderId, string? Traceparent);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        do
        {
            try
            {
                IEnumerable<Pending> pending;
                await using (var db = await data.OpenConnectionAsync(ct))
                    pending = await db.QueryAsync<Pending>("SELECT order_id,traceparent FROM checkouts WHERE phase <> 'CLEANED'");
                await Parallel.ForEachAsync(pending, new ParallelOptions { MaxDegreeOfParallelism = 3, CancellationToken = ct },
                    async (row, stop) =>
                    {
                        ActivityContext.TryParse(row.Traceparent, null, out var parent);
                        using var span = Hosting.Traces.StartActivity("order.recovery", ActivityKind.Internal, parent);
                        await saga.Advance(row.OrderId, stop);
                    });
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                log.LogWarning("Recovery deferred {Failure}", e.GetType().Name);
            }
        } while (await timer.WaitForNextTickAsync(ct));
    }
}
