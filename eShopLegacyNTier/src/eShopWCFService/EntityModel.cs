using Microsoft.EntityFrameworkCore;
using eShopWCFService.Models;

namespace eShopWCFService
{
    public partial class EntityModel : DbContext
    {
        public EntityModel(DbContextOptions<EntityModel> options) : base(options)
        {
        }

        public virtual DbSet<CatalogBrand> CatalogBrands { get; set; }
        public virtual DbSet<CatalogItem> CatalogItems { get; set; }
        public virtual DbSet<CatalogItemsStock> CatalogItemsStocks { get; set; }
        public virtual DbSet<CatalogType> CatalogTypes { get; set; }
        public virtual DbSet<DiscountItem> DiscountItems { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            bool isSqlServer = Database.IsSqlServer();

            // CatalogBrand.Brand: SQL Server varchar with IsUnicode(false); PostgreSQL uses text (always Unicode).
            var brandProperty = modelBuilder.Entity<CatalogBrand>()
                .Property(e => e.Brand)
                .HasMaxLength(50);
            if (isSqlServer)
                brandProperty.IsUnicode(false);

            // CatalogItem.Price: SQL Server uses money type; PostgreSQL uses numeric(19,4).
            var priceProperty = modelBuilder.Entity<CatalogItem>()
                .Property(e => e.Price);
            if (isSqlServer)
                priceProperty.HasColumnType("money");
            else
                priceProperty.HasColumnType("numeric(19,4)");

            // CatalogItemsStock explicit table mapping (portable).
            modelBuilder.Entity<CatalogItemsStock>()
                .ToTable("CatalogItemsStock");

            // CatalogType.Type: same Unicode treatment as Brand.
            var typeProperty = modelBuilder.Entity<CatalogType>()
                .Property(e => e.Type)
                .HasMaxLength(50);
            if (isSqlServer)
                typeProperty.IsUnicode(false);

            // CatalogItemsStock.Date / DiscountItem.Start / DiscountItem.End:
            // "date" column type is the same name on both SQL Server and PostgreSQL.
        }
    }
}
