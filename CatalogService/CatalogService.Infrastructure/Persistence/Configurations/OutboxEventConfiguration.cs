using CatalogService.Domain.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CatalogService.Infrastructure.Persistence.Configurations;

public class OutboxEventConfiguration : IEntityTypeConfiguration<OutboxEvent>
{
    public void Configure(EntityTypeBuilder<OutboxEvent> builder)
    {
        builder.ToTable("outbox_events", table =>
        {
            table.HasCheckConstraint("ck_outbox_events_attempts_nonnegative", "attempts >= 0");
        });

        builder.HasKey(outboxEvent => outboxEvent.EventId);

        builder.Property(outboxEvent => outboxEvent.EventId)
            .HasColumnName("event_id")
            .ValueGeneratedNever();

        builder.Property(outboxEvent => outboxEvent.AggregateId)
            .HasColumnName("aggregate_id")
            .IsRequired();

        builder.Property(outboxEvent => outboxEvent.EventType)
            .HasColumnName("event_type")
            .IsRequired();

        builder.Property(outboxEvent => outboxEvent.Payload)
            .HasColumnName("payload")
            .HasColumnType("jsonb")
            .IsRequired();

        builder.Property(outboxEvent => outboxEvent.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamp with time zone")
            .IsRequired();

        builder.Property(outboxEvent => outboxEvent.PublishedAt)
            .HasColumnName("published_at")
            .HasColumnType("timestamp with time zone")
            .IsRequired(false);

        builder.Property(outboxEvent => outboxEvent.Attempts)
            .HasColumnName("attempts")
            .IsRequired();

        builder.HasIndex(outboxEvent => new { outboxEvent.CreatedAt, outboxEvent.EventId })
            .HasDatabaseName("ix_outbox_events_pending")
            .HasFilter("published_at IS NULL");
    }
}
