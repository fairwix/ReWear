using Dapper;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using ReWear;

var builder = WebApplication.CreateBuilder(args);
var data = builder.AddStore("order");
builder.Services.AddSingleton(new StoreClient(Hosting.Required("ORDER_SERVICE_KEY")));
builder.Services.AddSingleton<Saga>();
builder.Services.AddHostedService<Recovery>();
var app = builder.Build();
await app.StartStore();
await using (var setup = await data.OpenConnectionAsync())
    await setup.ExecuteAsync("CREATE UNIQUE INDEX IF NOT EXISTS order_event_type ON outbox_events(aggregate_id,event_type)");

async Task<Receipt> Get(Guid user, Guid id)
{
    await using var db = await data.OpenConnectionAsync();
    var order = await db.QuerySingleOrDefaultAsync<Receipt>("""
        SELECT id AS order_id,status,total_minor,reason,created_at FROM orders WHERE user_id=@user AND id=@id
        """, new { user, id }) ?? throw Fault.Missing();
    order.Items = (await db.QueryAsync<Snapshot>("""
        SELECT product_id,title_snapshot AS title,price_minor FROM order_items WHERE order_id=@id ORDER BY product_id
        """, new { id })).ToArray();
    return order;
}

app.MapGet("/api/orders/{id:guid}", (HttpContext http, Guid id) => Get(http.Customer(), id));
app.MapGet("/api/orders", async (HttpContext http) =>
{
    var user = http.Customer();
    await using var db = await data.OpenConnectionAsync();
    var items = await db.QueryAsync<Receipt>("""
        SELECT id AS order_id,status,total_minor,reason,created_at FROM orders
        WHERE user_id=@user ORDER BY created_at DESC LIMIT 100
        """, new { user });
    return new { items };
});

app.MapPost("/api/orders", async (HttpContext http, Checkout body, Saga saga, StoreClient client) =>
{
    using var budget = new CancellationTokenSource(TimeSpan.FromMilliseconds(2500));
    var user = http.Customer();
    var key = http.Request.Headers["Idempotency-Key"].ToString();
    if (string.IsNullOrWhiteSpace(key) || key.Length > 128 || key.Contains(',') ||
        string.IsNullOrWhiteSpace(body.Recipient) || body.Recipient.Length > 160 ||
        string.IsNullOrWhiteSpace(body.Address) || body.Address.Length > 500 ||
        body.ExpectedTotalMinor <= 0 || body.PaymentResult is not ("SUCCESS" or "DECLINED")) throw Fault.Invalid();

    var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(body)));
    Guid id;
    bool created;
    await using (var db = await data.OpenConnectionAsync())
    await using (var tx = await db.BeginTransactionAsync())
    {
        // Serialize the initial read as well. A replay never reads the now possibly empty cart.
        await db.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@lock,1))", new { @lock = user + key });
        var prior = await db.QuerySingleOrDefaultAsync<Prior>("""
            SELECT order_id,request_hash FROM orders JOIN checkouts ON order_id=id
            WHERE user_id=@user AND idempotency_key=@key
            """, new { user, key });
        created = prior == null;
        if (prior != null)
        {
            if (prior.RequestHash != hash) throw Fault.Conflict("KEY_REUSED", "Для другой покупки нужен новый ключ");
            id = prior.OrderId;
        }
        else
        {
            var cart = await client.Send<Cart>(HttpMethod.Get, Saga.CartUrl + user, ct: budget.Token);
            if (!Hosting.ValidIds(cart.Items.Select(i => i.ProductId).ToArray())) throw Fault.Invalid("Корзина пуста");
            id = Guid.NewGuid();
            await db.ExecuteAsync("""
                INSERT INTO orders(id,user_id,idempotency_key) VALUES(@id,@user,@key);
                INSERT INTO checkouts(order_id,selection,recipient,address,expected_total_minor,request_hash,traceparent)
                VALUES(@id,CAST(@items AS jsonb),@Recipient,@Address,@ExpectedTotalMinor,@hash,@trace);
                INSERT INTO payment_attempts(order_id,result) VALUES(@id,@PaymentResult)
                """, new { id, user, key, items = JsonSerializer.Serialize(cart.Items), body.Recipient, body.Address,
                    body.ExpectedTotalMinor, hash, body.PaymentResult, trace = Activity.Current?.Id });
        }
        await tx.CommitAsync();
    }

    if (created) await saga.Advance(id, budget.Token);
    var receipt = await Get(user, id);
    return Results.Json(receipt, statusCode: receipt.Status == "PROCESSING" ? 202 : created ? 201 : 200);
});
app.Run();

record Prior(Guid OrderId, string RequestHash);
record Cart(CartItem[] Items);
record CartItem(Guid CartItemId, Guid ProductId);
record Checkout(string Recipient, string Address, long ExpectedTotalMinor, string PaymentResult);
record Snapshot(Guid ProductId, string Title, long PriceMinor);
record Receipt(Guid OrderId, string Status, long? TotalMinor, string? Reason, DateTime CreatedAt)
{
    public string Currency => "RUB";
    public Snapshot[] Items { get; set; } = [];
}
