using CatalogService.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CatalogService.Infrastructure.Persistence.Configurations;

public class AvailabilityConfiguration : IEntityTypeConfiguration<Availability>
{
    public void Configure(EntityTypeBuilder<Availability> builder)
    {
        builder.ToTable("availability", table =>
        {
            table.HasCheckConstraint(
                "ck_availability_status",
                "status IN ('Available', 'Reserved', 'Sold')");

            table.HasCheckConstraint(
                "ck_availability_reservation_order",
                "(status <> 'Available' OR reservation_order_id IS NULL) " +
                "AND (status <> 'Reserved' OR reservation_order_id IS NOT NULL) " +
                "AND (reservation_order_id IS NULL OR " +
                "reservation_order_id <> '00000000-0000-0000-0000-000000000000'::uuid)");

            table.HasCheckConstraint("ck_availability_version_positive", "version > 0");
        });

        builder.HasKey(availability => availability.ProductId);

        builder.Property(availability => availability.ProductId)
            .HasColumnName("product_id")
            .ValueGeneratedNever();

        builder.Property(availability => availability.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .IsRequired();

        builder.Property(availability => availability.ReservationOrderId)
            .HasColumnName("reservation_order_id")
            .IsRequired(false);

        builder.Property(availability => availability.Version)
            .HasColumnName("version")
            .HasColumnType("bigint")
            .IsConcurrencyToken()
            .IsRequired();

        builder.Property(availability => availability.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamp with time zone")
            .IsRequired();

        builder.HasOne<Product>()
            .WithOne()
            .HasForeignKey<Availability>(availability => availability.ProductId);
    }
}
