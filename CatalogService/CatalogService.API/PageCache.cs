using CatalogService.Application.Products.GetProducts;
using CatalogService.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;
using System.Text.Json;
using System.Diagnostics.Metrics;

public sealed class PageCache : IDisposable
{
    private const string Key = "rewear:catalog:first-page:v1";
    private static readonly Counter<long> Count = new Meter("ReWear").CreateCounter<long>("catalog.cache");
    private readonly Task<ConnectionMultiplexer>? redis;

    public PageCache(IConfiguration config)
    {
        if (config["REDIS_URL"] is not string address) return;
        var options = ConfigurationOptions.Parse(address);
        options.AbortOnConnectFail = false;
        options.ConnectRetry = 0;
        options.AsyncTimeout = 30;
        options.BacklogPolicy = BacklogPolicy.FailFast;
        redis = ConnectionMultiplexer.ConnectAsync(options);
    }

    private record Entry(Guid ProductId, string Title, long PriceMinor, string Size, Guid? ImageId);
    private record Page(Entry[] Items, int Total);

    private async Task<T?> Try<T>(Func<IDatabase, Task<T>> action)
    {
        if (redis is not { IsCompletedSuccessfully: true } || !redis.Result.IsConnected) return default;
        try { return await action(redis.Result.GetDatabase()).WaitAsync(TimeSpan.FromMilliseconds(30)); }
        catch (Exception e) when (e is RedisException or TimeoutException or JsonException) { return default; }
    }

    public async Task<GetProductsResult?> Read(CatalogDbContext db, CancellationToken ct)
    {
        var page = await Try(async r =>
        {
            var json = await r.StringGetAsync(Key);
            return json.IsNull ? null : JsonSerializer.Deserialize<Page>(json.ToString());
        });
        Count.Add(1, new KeyValuePair<string,object?>("result", page == null ? "miss" : "hit"));
        if (page == null) return null;
        var ids = page.Items.Select(i => i.ProductId).ToArray();
        var current = await db.Availabilities.AsNoTracking().Where(a => ids.Contains(a.ProductId))
            .ToDictionaryAsync(a => a.ProductId, a => a.Status, ct);
        if (current.Count != ids.Length) return null;
        return new GetProductsResult
        {
            Page = 1, Total = page.Total,
            Items = page.Items.Select(i => new ProductListItem
            {
                ProductId = i.ProductId, Title = i.Title, PriceMinor = i.PriceMinor,
                Size = i.Size, ImageId = i.ImageId, Status = current[i.ProductId]
            }).ToArray()
        };
    }

    public Task Write(GetProductsResult list) => Try(r => r.StringSetAsync(Key,
        JsonSerializer.Serialize(new Page(list.Items.Select(i =>
            new Entry(i.ProductId,i.Title,i.PriceMinor,i.Size,i.ImageId)).ToArray(), list.Total)), TimeSpan.FromSeconds(60)));
    public Task Clear() => Try(r => r.KeyDeleteAsync(Key));
    public void Dispose() { if (redis?.IsCompletedSuccessfully == true) redis.Result.Dispose(); }
}
