using Dapper;
using Npgsql;
using ReWear;

var builder = WebApplication.CreateBuilder(args);
var data = builder.AddStore("cart");
builder.Services.AddHostedService<AvailabilityConsumer>();
using var catalog = new StoreClient(Hosting.Required("CART_SERVICE_KEY"));
var productsUrl = Hosting.Required("CATALOG_URL") + "/internal/products?ids=";
var app = builder.Build();
await app.StartStore();

async Task<Selection> Read(Guid user)
{
    await using var db = await data.OpenConnectionAsync();
    var cartId = await db.QuerySingleOrDefaultAsync<Guid?>("SELECT id FROM carts WHERE user_id=@user", new { user });
    if (cartId == null) return new(null, []);
    var items = await db.QueryAsync<Item>("""
        SELECT id AS cart_item_id, product_id FROM cart_items WHERE cart_id=@cartId ORDER BY added_at,id
        """, new { cartId });
    return new(cartId, items.ToArray());
}

app.MapGet("/internal/carts/{user:guid}", (HttpContext http, Guid user) =>
{
    http.CheckService();
    return Read(user);
});

app.MapGet("/api/cart", async (HttpContext http) =>
{
    var cart = await Read(http.Customer());
    var ids = cart.Items.Select(i => i.ProductId);
    Product[] live = cart.Items.Length == 0 ? [] :
        (await catalog.Send<Lookup>(HttpMethod.Get, productsUrl + string.Join(",", ids))).Items;
    var items = cart.Items.Select(i =>
    {
        var p = live.FirstOrDefault(p => p.Id == i.ProductId);
        return new { i.CartItemId, i.ProductId, title = p?.Title, price_minor = p?.PriceMinor, status = p?.Status ?? "NOT_FOUND" };
    }).ToArray();
    long? total = items.All(i => i.price_minor != null) ? items.Sum(i => i.price_minor) : null;
    return new { items, total_minor = total };
});

app.MapPost("/api/cart/items", async (HttpContext http, Add body) =>
{
    var user = http.Customer();
    var product = body.ProductId;
    if (product == Guid.Empty) throw Fault.Invalid();
    await using var db = await data.OpenConnectionAsync();
    await using var tx = await db.BeginTransactionAsync();
    var cart = await db.QuerySingleAsync<Guid>("""
        INSERT INTO carts(user_id) VALUES(@user)
        ON CONFLICT(user_id) DO UPDATE SET updated_at=now() RETURNING id
        """, new { user });
    var existing = (await db.QueryAsync<Item>(
        "SELECT id AS cart_item_id,product_id FROM cart_items WHERE cart_id=@cart", new { cart })).ToList();
    if (existing.FirstOrDefault(i => i.ProductId == product) is Item previous) return Results.Ok(previous);
    if (existing.Count >= 10) throw new Fault(422, "CART_LIMIT", "В корзине помещается до 10 вещей");
    var live = await catalog.Send<Lookup>(HttpMethod.Get, productsUrl + product);
    var detail = live.Items.SingleOrDefault() ?? throw Fault.Missing();
    if (detail.Status != "AVAILABLE") throw Fault.Conflict("PRODUCT_UNAVAILABLE", "Вещь уже недоступна");
    var id = await db.QuerySingleAsync<Guid>(
        "INSERT INTO cart_items(cart_id,product_id) VALUES(@cart,@product) RETURNING id", new { cart, product });
    await db.Enqueue(id, "CartItemAdded", user, body);
    await tx.CommitAsync();
    return Results.Json(new Item(id, product), statusCode: 201);
});

async Task<Guid[]> Remove(Guid user, Guid[] ids)
{
    await using var db = await data.OpenConnectionAsync();
    return (await db.QueryAsync<Guid>("""
        WITH owned AS (UPDATE carts SET updated_at=now() WHERE user_id=@user RETURNING id)
        DELETE FROM cart_items WHERE cart_id IN (SELECT id FROM owned) AND id=ANY(@ids) RETURNING id
        """, new { user, ids })).ToArray();
}

app.MapDelete("/api/cart/items/{id:guid}", async (HttpContext http, Guid id) =>
{
    await Remove(http.Customer(), [id]);
    return Results.NoContent();
});

app.MapPost("/internal/carts/{user:guid}/remove-items", async (HttpContext http, Guid user, Removal body) =>
{
    http.CheckService();
    if (!Hosting.ValidIds(body.CartItemIds)) throw Fault.Invalid();
    return new { removed_ids = await Remove(user, body.CartItemIds) };
});
app.Run();

record Item(Guid CartItemId, Guid ProductId);
record Selection(Guid? CartId, Item[] Items);
record Add(Guid ProductId);
record Removal(Guid[] CartItemIds);
record Product(Guid Id, string Title, long PriceMinor, string Status);
record Lookup(Product[] Items);
