using System.Data.Common;

namespace eShopLegacyMVC.Data
{
    /// <summary>
    /// Creates provider-specific <see cref="DbConnection"/> instances using the connection string
    /// that matches the resolved <see cref="DatabaseProvider"/>.
    /// All code that needs a raw DbConnection must obtain it here.
    /// EF Core manages its own connections internally through the registered provider; this factory
    /// serves raw ADO.NET paths and ensures no <c>new SqlConnection</c> appears elsewhere.
    /// </summary>
    public interface IDbConnectionFactory
    {
        /// <summary>Creates (but does not open) a new <see cref="DbConnection"/>.</summary>
        DbConnection CreateConnection();
    }
}
