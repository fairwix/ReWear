using CatalogService.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CatalogService.Infrastructure.Persistence.Configurations;

public class ProductDetailsConfiguration : IEntityTypeConfiguration<ProductDetails>
{
    public void Configure(EntityTypeBuilder<ProductDetails> builder)
    {
        builder.ToTable("product_details");

        builder.HasKey(details => details.ProductId);

        builder.Property(details => details.ProductId)
            .HasColumnName("product_id")
            .ValueGeneratedNever();

        builder.Property(details => details.Brand)
            .HasColumnName("brand")
            .IsRequired();

        builder.Property(details => details.Condition)
            .HasColumnName("condition")
            .IsRequired();

        builder.Property(details => details.ImageId)
            .HasColumnName("image_id");

        builder.HasOne<Product>()
            .WithOne()
            .HasForeignKey<ProductDetails>(details => details.ProductId);
    }
}
