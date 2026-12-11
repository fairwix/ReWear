using CatalogService.Domain.Catalog;
using CatalogService.Domain.Outbox;
using CatalogService.Domain.Products;
using CatalogService.Domain.Reservations;
using CatalogService.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
namespace CatalogService.Infrastructure.Persistence;

public class CatalogDbContext : DbContext
{
    public CatalogDbContext(DbContextOptions<CatalogDbContext> options)
        : base(options)
    {
    }
    
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfiguration(new ProductConfiguration());
        modelBuilder.ApplyConfiguration(new ProductDetailsConfiguration());
        modelBuilder.ApplyConfiguration(new AvailabilityConfiguration());
        modelBuilder.ApplyConfiguration(new ReservationItemConfiguration());
        modelBuilder.ApplyConfiguration(new ReservationConfiguration());
        modelBuilder.ApplyConfiguration(new OutboxEventConfiguration());
        modelBuilder.ApplyConfiguration(new CatalogPageConfiguration());
        modelBuilder.ApplyConfiguration(new SearchPresetConfiguration());
    }
    
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductDetails> ProductDetails => Set<ProductDetails>();
    public DbSet<Availability> Availabilities => Set<Availability>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<ReservationItem> ReservationItems => Set<ReservationItem>();
    public DbSet<OutboxEvent> OutboxEvents => Set<OutboxEvent>();
    public DbSet<CatalogPage> CatalogPages => Set<CatalogPage>();
    public DbSet<SearchPreset> SearchPresets => Set<SearchPreset>();
}
