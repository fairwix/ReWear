using CatalogService.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CatalogService.Infrastructure.Persistence.Configurations;

public class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("products", table => table.HasCheckConstraint("ck_products_price_minor_positive", "price_minor > 0" ));

        builder.HasKey(product => product.Id);

        builder.Property(product => product.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(product => product.Title)
            .HasColumnName("title")
            .IsRequired();

        builder.Property(product => product.Category)
            .HasColumnName("category")
            .IsRequired();

        builder.Property(product => product.Size)
            .HasColumnName("size")
            .IsRequired();

        builder.Property(product => product.Description)
            .HasColumnName("description")
            .IsRequired();

        builder.Property(product => product.PriceMinor)
            .HasColumnName("price_minor")
            .HasColumnType("bigint")
            .IsRequired();
    }
}
