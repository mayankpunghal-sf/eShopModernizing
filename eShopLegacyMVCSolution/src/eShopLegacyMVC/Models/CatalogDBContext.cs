using Microsoft.EntityFrameworkCore;

namespace eShopLegacyMVC.Models
{
    public class CatalogDBContext : DbContext
    {
        public CatalogDBContext(DbContextOptions<CatalogDBContext> options) : base(options)
        {
        }

        public DbSet<CatalogItem> CatalogItems { get; set; }
        public DbSet<CatalogBrand> CatalogBrands { get; set; }
        public DbSet<CatalogType> CatalogTypes { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            ConfigureCatalogType(modelBuilder);
            ConfigureCatalogBrand(modelBuilder);
            ConfigureCatalogItem(modelBuilder);

            base.OnModelCreating(modelBuilder);
        }

        private static void ConfigureCatalogType(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<CatalogType>().ToTable("CatalogType");
            modelBuilder.Entity<CatalogType>().HasKey(ci => ci.Id);
            // ValueGeneratedNever: IDs are assigned by the HiLo sequence generator in CatalogDBInitializer.
            // Matches CatalogItem treatment and prevents EF Core from creating an IDENTITY/serial column.
            modelBuilder.Entity<CatalogType>().Property(ci => ci.Id).ValueGeneratedNever().IsRequired();
            modelBuilder.Entity<CatalogType>().Property(cb => cb.Type).IsRequired().HasMaxLength(100);
        }

        private static void ConfigureCatalogBrand(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<CatalogBrand>().ToTable("CatalogBrand");
            modelBuilder.Entity<CatalogBrand>().HasKey(ci => ci.Id);
            // ValueGeneratedNever: IDs are assigned by the HiLo sequence generator in CatalogDBInitializer.
            modelBuilder.Entity<CatalogBrand>().Property(ci => ci.Id).ValueGeneratedNever().IsRequired();
            modelBuilder.Entity<CatalogBrand>().Property(cb => cb.Brand).IsRequired().HasMaxLength(100);
        }

        private static void ConfigureCatalogItem(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<CatalogItem>().ToTable("Catalog");
            modelBuilder.Entity<CatalogItem>().HasKey(ci => ci.Id);
            modelBuilder.Entity<CatalogItem>().Property(ci => ci.Id).ValueGeneratedNever().IsRequired();
            modelBuilder.Entity<CatalogItem>().Property(ci => ci.Name).IsRequired().HasMaxLength(50);
            modelBuilder.Entity<CatalogItem>().Property(ci => ci.Price).IsRequired();
            modelBuilder.Entity<CatalogItem>().Property(ci => ci.PictureFileName).IsRequired();
            modelBuilder.Entity<CatalogItem>().Ignore(ci => ci.PictureUri);

            modelBuilder.Entity<CatalogItem>()
                .HasOne(ci => ci.CatalogBrand)
                .WithMany()
                .HasForeignKey(ci => ci.CatalogBrandId);

            modelBuilder.Entity<CatalogItem>()
                .HasOne(ci => ci.CatalogType)
                .WithMany()
                .HasForeignKey(ci => ci.CatalogTypeId);
        }
    }
}
