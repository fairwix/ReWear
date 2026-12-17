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
                    demoProduct.Id, "Винтаж", demoProduct.Condition, demoProduct.ImageId));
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
                ProductSort.PriceAscending, 3),
            new SearchPreset(
                Guid.Parse("30000000-0000-0000-0000-000000000005"),
                page.Id, "Аксессуары", new SearchPresetFilters(category: "Аксессуары"),
                ProductSort.PriceAscending, 4),
            new SearchPreset(
                Guid.Parse("30000000-0000-0000-0000-000000000006"),
                page.Id, "Джинсы", new SearchPresetFilters(category: "Джинсы"),
                ProductSort.PriceAscending, 5)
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
        string Condition,
        Guid ImageId)[] DemoProducts =
    {
        (Guid.Parse("40000000-0000-0000-0000-000000000001"), "Кожаная куртка", "Куртки", "M",
            790000, "Бордовая кожа, следы носки на швах. Грудь 96 · длина 54 см.", "Есть потёртости", Guid.Parse("50000000-0000-0000-0000-000000000001")),
        (Guid.Parse("40000000-0000-0000-0000-000000000002"), "Рубашка в полоску", "Рубашки", "S",
            230000, "Свободный крой, хлопок. Отличное состояние. Грудь 104 · длина 68 см.", "Отличное", Guid.Parse("50000000-0000-0000-0000-000000000001")),
        (Guid.Parse("40000000-0000-0000-0000-000000000003"), "Сумка-багет", "Аксессуары", "Без размера",
            290000, "Чёрная сумка с пряжкой. Небольшие потёртости. 28 × 16 · ручка 42 см.", "Хорошее", Guid.Parse("50000000-0000-0000-0000-000000000001")),
        (Guid.Parse("40000000-0000-0000-0000-000000000004"), "Олимпийка с лампасами", "Куртки", "S",
            340000, "Красный трикотаж, воротник-стойка, двойная молния. Грудь 86 · длина 53 см.", "Отличное", Guid.Parse("50000000-0000-0000-0000-000000000002")),
        (Guid.Parse("40000000-0000-0000-0000-000000000005"), "Широкие джинсы", "Джинсы", "M",
            450000, "Светлый деним с потёртостями на коленях. Пояс 76 · шаговый шов 77 см.", "Хорошее", Guid.Parse("50000000-0000-0000-0000-000000000002")),
        (Guid.Parse("40000000-0000-0000-0000-000000000006"), "Сумка с вишнями", "Аксессуары", "Без размера",
            260000, "Серебристая сумка на плечо. Брелок в комплекте. 25 × 14 · ручка 45 см.", "Отличное", Guid.Parse("50000000-0000-0000-0000-000000000002")),
        (Guid.Parse("40000000-0000-0000-0000-000000000007"), "Худи на молнии", "Худи", "M",
            280000, "Серый меланж, два кармана. Грудь 110 · длина 61 см.", "Хорошее", Guid.Parse("50000000-0000-0000-0000-000000000002")),
        (Guid.Parse("40000000-0000-0000-0000-000000000008"), "Джинсовая юбка", "Юбки", "S",
            320000, "Длина миди, разрез спереди. Пояс 68 · длина 76 см.", "Отличное", Guid.Parse("50000000-0000-0000-0000-000000000002")),
        (Guid.Parse("40000000-0000-0000-0000-000000000009"), "Сапоги на платформе", "Обувь", "38",
            590000, "Квадратный мыс, небольшие заломы на сгибах. Стелька 24,5 · каблук 8 см.", "Есть заломы", Guid.Parse("50000000-0000-0000-0000-000000000002")),
        (Guid.Parse("40000000-0000-0000-0000-000000000010"), "Топ в пайетках", "Топы", "S",
            640000, "Розовые пайетки на эластичной основе. На спинке не хватает двух пайеток. Грудь 84 · длина 50 см.", "Хорошее", Guid.Parse("50000000-0000-0000-0000-000000000003")),
        (Guid.Parse("40000000-0000-0000-0000-000000000011"), "Короткая шуба", "Куртки", "M",
            1740000, "Молочный искусственный мех, атласная подкладка. Застёжка на крючок. Грудь 104 · рукав 59 см.", "Отличное", Guid.Parse("50000000-0000-0000-0000-000000000003")),
        (Guid.Parse("40000000-0000-0000-0000-000000000012"), "Розовые очки", "Аксессуары", "Универсальный",
            180000, "Узкие линзы со стразами. Мелкие царапины на дужке. Ширина 14 · дужка 13 см.", "Хорошее", Guid.Parse("50000000-0000-0000-0000-000000000003")),
        (Guid.Parse("40000000-0000-0000-0000-000000000013"), "Ремень со стразами", "Аксессуары", "S–M",
            220000, "Широкая пряжка и четыре ряда стразов. Потёртости с изнанки. Длина 96 · ширина 4 см.", "Хорошее", Guid.Parse("50000000-0000-0000-0000-000000000003")),
        (Guid.Parse("40000000-0000-0000-0000-000000000014"), "Джинсы клёш", "Джинсы", "M",
            890000, "Низкая посадка, расклёшенные от колена штанины. Край слегка обтрёпан. Пояс 74 · шаговый шов 81 см.", "Хорошее", Guid.Parse("50000000-0000-0000-0000-000000000003")),
        (Guid.Parse("40000000-0000-0000-0000-000000000015"), "Леопардовая сумка", "Аксессуары", "Без размера",
            1290000, "Мягкий короткий ворс, застёжка на молнии. Внутри карман для раскладушки. 27 × 15 · ручка 40 см.", "Отличное", Guid.Parse("50000000-0000-0000-0000-000000000003")),
        (Guid.Parse("40000000-0000-0000-0000-000000000016"), "Кожаная куртка", "Куртки", "S",
            830000, "Бордовая кожа, следы носки на швах.", "Есть потёртости", Guid.Parse("50000000-0000-0000-0000-000000000001")),
        (Guid.Parse("40000000-0000-0000-0000-000000000017"), "Рубашка в полоску", "Рубашки", "L",
            270000, "Свободный крой, хлопок. Отличное состояние.", "Отличное", Guid.Parse("50000000-0000-0000-0000-000000000001")),
        (Guid.Parse("40000000-0000-0000-0000-000000000018"), "Олимпийка с лампасами", "Куртки", "M",
            380000, "Красный трикотаж, воротник-стойка, двойная молния.", "Отличное", Guid.Parse("50000000-0000-0000-0000-000000000002")),
        (Guid.Parse("40000000-0000-0000-0000-000000000019"), "Широкие джинсы", "Джинсы", "L",
            490000, "Светлый деним с потёртостями на коленях.", "Хорошее", Guid.Parse("50000000-0000-0000-0000-000000000002")),
        (Guid.Parse("40000000-0000-0000-0000-000000000020"), "Джинсовая юбка", "Юбки", "M",
            360000, "Длина миди, разрез спереди.", "Отличное", Guid.Parse("50000000-0000-0000-0000-000000000002")),
        (Guid.Parse("40000000-0000-0000-0000-000000000021"), "Топ в пайетках", "Топы", "XS",
            680000, "Розовые пайетки на эластичной основе. На спинке не хватает двух пайеток.", "Хорошее", Guid.Parse("50000000-0000-0000-0000-000000000003")),
    };
}
