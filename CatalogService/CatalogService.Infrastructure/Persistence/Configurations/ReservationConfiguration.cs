using CatalogService.Domain.Reservations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CatalogService.Infrastructure.Persistence.Configurations;

public class ReservationConfiguration : IEntityTypeConfiguration<Reservation>
{
    public void Configure(EntityTypeBuilder<Reservation> builder)
    {
        builder.ToTable("reservations", table =>
        {
            table.HasCheckConstraint(
                "ck_reservations_state",
                "state IN ('Active', 'Completed', 'Released')");
        });

        builder.HasKey(reservation => reservation.OrderId);

        builder.Property(reservation => reservation.OrderId)
            .HasColumnName("order_id")
            .ValueGeneratedNever();

        builder.Property(reservation => reservation.State)
            .HasColumnName("state")
            .HasConversion<string>()
            .IsRequired();

        builder.Property(reservation => reservation.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamp with time zone")
            .IsRequired();

        builder.Property(reservation => reservation.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamp with time zone")
            .IsRequired();

        builder.Navigation(reservation => reservation.Items)
            .HasField("_items")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
