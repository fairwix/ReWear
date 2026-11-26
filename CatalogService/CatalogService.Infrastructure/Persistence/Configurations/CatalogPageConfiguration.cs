using CatalogService.Domain.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CatalogService.Infrastructure.Persistence.Configurations;

public class CatalogPageConfiguration : IEntityTypeConfiguration<CatalogPage>
{
    public void Configure(EntityTypeBuilder<CatalogPage> builder)
    {
        builder.ToTable("catalog_pages");

        builder.HasKey(page => page.Id);

        builder.Property(page => page.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(page => page.Slug)
            .HasColumnName("slug")
            .IsRequired();

        builder.Property(page => page.Title)
            .HasColumnName("title")
            .IsRequired();

        builder.HasIndex(page => page.Slug)
            .HasDatabaseName("ix_catalog_pages_slug")
            .IsUnique();
    }
}
