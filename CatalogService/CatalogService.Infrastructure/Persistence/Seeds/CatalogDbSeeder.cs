using System.Data;
using CatalogService.Domain.Catalog;
using CatalogService.Domain.Products;
using Microsoft.EntityFrameworkCore;

namespace CatalogService.Infrastructure.Persistence.Seeds;

public static class CatalogDbSeeder
{
    public static async Task<int> SeedAsync(
        CatalogDbContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        await using var transaction = await context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        var productIds = DemoProducts.Select(product => product.Id).ToArray();

        var existingProductIds = await context.Products
            .Where(product => productIds.Contains(product.Id))
            .Select(product => product.Id)
            .ToHashSetAsync(cancellationToken);

        var existingDetailsIds = await context.ProductDetails
            .Where(details => productIds.Contains(details.ProductId))
            .Select(details => details.ProductId)
            .ToHashSetAsync(cancellationToken);

        var existingAvailabilityIds = await context.Availabilities
            .Where(availability => productIds.Contains(availability.ProductId))
            .Select(availability => availability.ProductId)
            .ToHashSetAsync(cancellationToken);

        var now = DateTimeOffset.UtcNow;

        foreach (var demoProduct in DemoProducts)
        {
            if (!existingProductIds.Contains(demoProduct.Id))
            {
                context.Products.Add(new Product(
                    demoProduct.Id,
                    demoProduct.Title,
                    demoProduct.Category,
                    demoProduct.Size,
                    demoProduct.Description,
                    demoProduct.PriceMinor));
            }

            if (!existingDetailsIds.Contains(demoProduct.Id))
            {
                context.ProductDetails.Add(new ProductDetails(
                    demoProduct.Id, demoProduct.Brand, "Хорошее", null));
            }

            if (!existingAvailabilityIds.Contains(demoProduct.Id))
            {
                context.Availabilities.Add(new Availability(demoProduct.Id, now));
            }
        }

        var page = await context.CatalogPages
            .SingleOrDefaultAsync(page => page.Slug == "home", cancellationToken);

        if (page is null)
        {
            page = new CatalogPage(
                Guid.Parse("20000000-0000-0000-0000-000000000001"),
                "home",
                "Каталог ReWear");

            context.CatalogPages.Add(page);
        }

        var presets = new[]
        {
            new SearchPreset(
                Guid.Parse("30000000-0000-0000-0000-000000000001"),
                page.Id, "Куртки",
                new SearchPresetFilters(category: "Куртки"),
                ProductSort.PriceAscending, 0),
            new SearchPreset(
                Guid.Parse("30000000-0000-0000-0000-000000000002"),
                page.Id, "Рубашки",
                new SearchPresetFilters(category: "Рубашки"),
                ProductSort.PriceAscending, 1),
            new SearchPreset(
                Guid.Parse("30000000-0000-0000-0000-000000000003"),
                page.Id, "Размер M",
                new SearchPresetFilters(size: "M"),
                ProductSort.PriceAscending, 2),
            new SearchPreset(
                Guid.Parse("30000000-0000-0000-0000-000000000004"),
                page.Id, "До 3 000 ₽",
                new SearchPresetFilters(maxPriceMinor: 300000),
                ProductSort.PriceAscending, 3)
        };

        var presetIds = presets.Select(preset => preset.Id).ToArray();

        var existingPresetIds = await context.SearchPresets
            .Where(preset => presetIds.Contains(preset.Id))
            .Select(preset => preset.Id)
            .ToHashSetAsync(cancellationToken);

        foreach (var preset in presets)
        {
            if (!existingPresetIds.Contains(preset.Id))
            {
                context.SearchPresets.Add(preset);
            }
        }

        var savedEntries = await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return savedEntries;
    }

    private static readonly (
        Guid Id,
        string Title,
        string Category,
        string Size,
        long PriceMinor,
        string Description,
        string Brand)[] DemoProducts =
    {
        (Guid.Parse("10000000-0000-0000-0000-000000000001"), "Джинсовая куртка Levi's", "Куртки", "M",
            450000, "Синяя джинсовая куртка прямого кроя.", "Levi's"),
        (Guid.Parse("10000000-0000-0000-0000-000000000002"), "Кожаная куртка Mango", "Куртки", "S",
            690000, "Чёрная кожаная куртка с боковой молнией.", "Mango"),
        (Guid.Parse("10000000-0000-0000-0000-000000000003"), "Ветровка Nike", "Куртки", "L",
            280000, "Лёгкая ветровка с капюшоном.", "Nike"),
        (Guid.Parse("10000000-0000-0000-0000-000000000004"), "Вельветовая куртка Uniqlo", "Куртки", "M",
            320000, "Коричневая вельветовая куртка на пуговицах.", "Uniqlo"),
        (Guid.Parse("10000000-0000-0000-0000-000000000005"), "Бомбер Adidas", "Куртки", "XL",
            390000, "Тёмно-синий бомбер с трикотажными манжетами.", "Adidas"),
        (Guid.Parse("10000000-0000-0000-0000-000000000006"), "Укороченная куртка Zara", "Куртки", "S",
            250000, "Бежевая укороченная куртка с накладными карманами.", "Zara"),
        (Guid.Parse("10000000-0000-0000-0000-000000000007"), "Рубашка в клетку Levi's", "Рубашки", "M",
            190000, "Хлопковая рубашка в красно-синюю клетку.", "Levi's"),
        (Guid.Parse("10000000-0000-0000-0000-000000000008"), "Льняная рубашка Uniqlo", "Рубашки", "L",
            220000, "Белая льняная рубашка свободного кроя.", "Uniqlo"),
        (Guid.Parse("10000000-0000-0000-0000-000000000009"), "Джинсовая рубашка Wrangler", "Рубашки", "M",
            260000, "Голубая джинсовая рубашка на кнопках.", "Wrangler"),
        (Guid.Parse("10000000-0000-0000-0000-000000000010"), "Полосатая рубашка Gant", "Рубашки", "XL",
            340000, "Хлопковая рубашка в тонкую синюю полоску.", "Gant"),
        (Guid.Parse("10000000-0000-0000-0000-000000000011"), "Рубашка из вискозы Mango", "Рубашки", "S",
            150000, "Зелёная рубашка с коротким рукавом.", "Mango"),
        (Guid.Parse("10000000-0000-0000-0000-000000000012"), "Фланелевая рубашка H&M", "Рубашки", "L",
            130000, "Мягкая фланелевая рубашка в клетку.", "H&M"),
        (Guid.Parse("10000000-0000-0000-0000-000000000013"), "Прямые джинсы Levi's 501", "Джинсы", "M",
            420000, "Синие джинсы прямого кроя с застёжкой на пуговицах.", "Levi's"),
        (Guid.Parse("10000000-0000-0000-0000-000000000014"), "Чёрные джинсы Wrangler", "Джинсы", "L",
            290000, "Чёрные джинсы с высокой посадкой.", "Wrangler"),
        (Guid.Parse("10000000-0000-0000-0000-000000000015"), "Светлые джинсы Zara", "Джинсы", "S",
            180000, "Светло-голубые джинсы свободного кроя.", "Zara"),
        (Guid.Parse("10000000-0000-0000-0000-000000000016"), "Джинсы mom Mango", "Джинсы", "M",
            230000, "Джинсы с высокой посадкой и зауженным низом.", "Mango"),
        (Guid.Parse("10000000-0000-0000-0000-000000000017"), "Джинсы relaxed Uniqlo", "Джинсы", "XL",
            270000, "Тёмно-синие джинсы расслабленного кроя.", "Uniqlo"),
        (Guid.Parse("10000000-0000-0000-0000-000000000018"), "Серые джинсы Lee", "Джинсы", "L",
            310000, "Серые джинсы классического прямого кроя.", "Lee"),
        (Guid.Parse("10000000-0000-0000-0000-000000000019"), "Шерстяной свитер Uniqlo", "Свитеры", "M",
            240000, "Бордовый шерстяной свитер с круглым вырезом.", "Uniqlo"),
        (Guid.Parse("10000000-0000-0000-0000-000000000020"), "Свитер крупной вязки H&M", "Свитеры", "S",
            170000, "Кремовый свитер крупной вязки.", "H&M"),
        (Guid.Parse("10000000-0000-0000-0000-000000000021"), "Кардиган Mango", "Свитеры", "L",
            290000, "Серый кардиган с V-образным вырезом.", "Mango"),
        (Guid.Parse("10000000-0000-0000-0000-000000000022"), "Свитер с узором Gant", "Свитеры", "XL",
            380000, "Тёмно-зелёный свитер с геометрическим узором.", "Gant"),
        (Guid.Parse("10000000-0000-0000-0000-000000000023"), "Хлопковый джемпер Zara", "Свитеры", "M",
            140000, "Синий хлопковый джемпер с круглым вырезом.", "Zara"),
        (Guid.Parse("10000000-0000-0000-0000-000000000024"), "Водолазка Benetton", "Свитеры", "S",
            210000, "Чёрная тонкая водолазка из шерстяной смеси.", "Benetton")
    };
}
