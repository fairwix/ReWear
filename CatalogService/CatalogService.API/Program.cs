using CatalogService.Application.Products.CreateProduct;
using CatalogService.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using CatalogService.Infrastructure.Persistence.Seeds;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddDbContext<CatalogDbContext>(options =>
    options.UseNpgsql(
        builder.Configuration.GetConnectionString("CatalogDb")
        ?? throw new InvalidOperationException("Не задана строка подключения ConnectionStrings:CatalogDb.")));

builder.Services.AddScoped<IProductWriter,EfProductWriter>();
builder.Services.AddScoped<CreateProductHandler>();

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var context = scope.ServiceProvider
        .GetRequiredService<CatalogDbContext>();
    await context.Database.MigrateAsync(
        app.Lifetime.ApplicationStopping);
    var count = await CatalogDbSeeder.SeedAsync(
        context,
        app.Lifetime.ApplicationStopping);

    Console.WriteLine($"Добавлено записей: {count}");
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.Run();
