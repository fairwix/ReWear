using CatalogService.API.Authentication;
using CatalogService.Application.Catalog.GetCatalogPage;
using CatalogService.Application.Products.CreateProduct;
using CatalogService.Application.Products.GetProductById;
using CatalogService.Application.Products.GetProducts;
using CatalogService.Application.Products.GetProductsByIds;
using CatalogService.Application.Products.UpdateProduct;
using CatalogService.Application.Reservations;
using CatalogService.Infrastructure.Images;
using CatalogService.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using CatalogService.Infrastructure.Persistence.Seeds;
using Microsoft.OpenApi;
using ReWear;

var builder = WebApplication.CreateBuilder(args);

builder.AddStore("catalog", builder.Configuration.GetConnectionString("CatalogDb"));
builder.Services.AddSingleton<PageCache>();
builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT"
    });

    foreach (var scheme in new[] { InternalServiceKeyAuthenticationHandler.CartScheme, InternalServiceKeyAuthenticationHandler.OrderScheme })
    {
        options.AddSecurityDefinition(scheme, new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.ApiKey,
            In = ParameterLocation.Header,
            Name = InternalServiceKeyAuthenticationHandler.HeaderName
        });
    }
    options.OperationFilter<CatalogSecurityOperationFilter>();
});
builder.Services.AddDbContext<CatalogDbContext>(options =>
    options.UseNpgsql(
        builder.Configuration.GetConnectionString("CatalogDb")
        ?? throw new InvalidOperationException("Не задана строка подключения ConnectionStrings:CatalogDb.")));

builder.Services.AddScoped<IProductWriter,EfProductWriter>();
builder.Services.AddScoped<CreateProductHandler>();
builder.Services.AddScoped<IProductUpdater, EfProductUpdater>();
builder.Services.AddScoped<UpdateProductHandler>();
builder.Services.AddHttpClient<IProductImageChecker, ImageServiceClient>(client =>
{
    var serviceKey = builder.Configuration["ImageService:ServiceKey"];
    if (Uri.TryCreate(builder.Configuration["ImageService:BaseUrl"], UriKind.Absolute, out var baseAddress)
        && baseAddress.Scheme is "http" or "https"
        && !string.IsNullOrWhiteSpace(serviceKey))
    {
        client.BaseAddress = baseAddress;
        client.DefaultRequestHeaders.Add("X-Service-Key", serviceKey);
    }

    client.Timeout = TimeSpan.FromSeconds(3);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<IProductReader,EfProductReader>();
builder.Services.AddScoped<GetProductByIdHandler>();
builder.Services.AddScoped<IProductListReader,EfProductListReader>();
builder.Services.AddScoped<GetProductsHandler>();
builder.Services.AddScoped<IProductsByIdsReader, EfProductsByIdsReader>();
builder.Services.AddScoped<GetProductsByIdsHandler>();
builder.Services.AddScoped<ICatalogPageReader, EfCatalogPageReader>();
builder.Services.AddScoped<GetCatalogPageHandler>();
builder.Services.AddScoped<IReservationService, EfReservationService>();
builder.Services.AddControllers(o => o.Filters.Add<ApiErrors>());
builder.Services.AddAuthentication("Bearer")
    .AddScheme<AuthenticationSchemeOptions, InternalServiceKeyAuthenticationHandler>(
        InternalServiceKeyAuthenticationHandler.CartScheme, "Cart", _ => { })
    .AddScheme<AuthenticationSchemeOptions, InternalServiceKeyAuthenticationHandler>(
        InternalServiceKeyAuthenticationHandler.OrderScheme, "Order", _ => { });
builder.Services.AddAuthorization();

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
    app.UseSwagger();
    app.UseSwaggerUI();
}

await app.StartStore(migrate: false);
app.UseAuthorization();
app.MapControllers();
app.Run();
