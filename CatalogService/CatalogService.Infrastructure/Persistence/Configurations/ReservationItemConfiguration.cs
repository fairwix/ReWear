using CatalogService.Domain.Products;
using CatalogService.Domain.Reservations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CatalogService.Infrastructure.Persistence.Configurations;

public class ReservationItemConfiguration : IEntityTypeConfiguration<ReservationItem>
{
    public void Configure(EntityTypeBuilder<ReservationItem> builder)
    {
        builder.ToTable("reservation_items", table =>
        {
            table.HasCheckConstraint(
                "ck_reservation_items_price_minor_positive",
                "price_minor > 0");
        });

        builder.HasKey(item => new { item.OrderId, item.ProductId });

        builder.Property(item => item.OrderId)
            .HasColumnName("order_id")
            .ValueGeneratedNever();

        builder.Property(item => item.ProductId)
            .HasColumnName("product_id")
            .ValueGeneratedNever();

        builder.Property(item => item.TitleSnapshot)
            .HasColumnName("title_snapshot")
            .IsRequired();

        builder.Property(item => item.PriceMinor)
            .HasColumnName("price_minor")
            .HasColumnType("bigint")
            .IsRequired();

        builder.HasOne<Reservation>()
            .WithMany(reservation => reservation.Items)
            .HasForeignKey(item => item.OrderId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(item => item.ProductId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
