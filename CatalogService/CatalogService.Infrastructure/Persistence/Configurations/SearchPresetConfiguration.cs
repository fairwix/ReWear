using System.Text.Json;
using CatalogService.Domain.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CatalogService.Infrastructure.Persistence.Configurations;

public class SearchPresetConfiguration : IEntityTypeConfiguration<SearchPreset>
{
    private static readonly JsonSerializerOptions FilterJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    public void Configure(EntityTypeBuilder<SearchPreset> builder)
    {
        builder.ToTable("search_presets", table =>
        {
            table.HasCheckConstraint("ck_search_presets_position_nonnegative", "position >= 0");
            table.HasCheckConstraint(
                "ck_search_presets_sort",
                "sort IN ('PriceAscending', 'PriceDescending')");
        });

        builder.HasKey(preset => preset.Id);

        builder.Property(preset => preset.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(preset => preset.PageId)
            .HasColumnName("page_id")
            .IsRequired();

        builder.Property(preset => preset.Title)
            .HasColumnName("title")
            .IsRequired();

        builder.Property(preset => preset.Filters)
            .HasColumnName("filters")
            .HasColumnType("jsonb")
            .HasConversion(
                filters => JsonSerializer.Serialize(filters, FilterJsonOptions),
                json => DeserializeFilters(json))
            .IsRequired();

        builder.Property(preset => preset.Sort)
            .HasColumnName("sort")
            .HasConversion<string>()
            .IsRequired();

        builder.Property(preset => preset.Position)
            .HasColumnName("position")
            .IsRequired();

        builder.HasOne<CatalogPage>()
            .WithMany()
            .HasForeignKey(preset => preset.PageId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    private static SearchPresetFilters DeserializeFilters(string json)
    {
        return JsonSerializer.Deserialize<SearchPresetFilters>(json, FilterJsonOptions)
            ?? throw new JsonException("Фильтры пресета не могут быть null.");
    }
}
