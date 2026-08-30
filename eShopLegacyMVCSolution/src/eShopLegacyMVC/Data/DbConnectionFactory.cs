using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Npgsql;
using System;
using System.Data.Common;

namespace eShopLegacyMVC.Data
{
    /// <summary>
    /// Selects the correct provider connection type based on the resolved <see cref="DatabaseProvider"/>
    /// and reads the matching named connection string from configuration.
    /// </summary>
    public sealed class DbConnectionFactory : IDbConnectionFactory
    {
        private readonly IDatabaseProviderAccessor _providerAccessor;
        private readonly IConfiguration _configuration;

        public DbConnectionFactory(IDatabaseProviderAccessor providerAccessor, IConfiguration configuration)
        {
            _providerAccessor = providerAccessor;
            _configuration = configuration;
        }

        /// <inheritdoc/>
        public DbConnection CreateConnection()
        {
            return _providerAccessor.Provider switch
            {
                DatabaseProvider.SqlServer =>
                    new SqlConnection(_configuration.GetConnectionString("SqlServer")),

                DatabaseProvider.PostgreSql =>
                    new NpgsqlConnection(_configuration.GetConnectionString("PostgreSql")),

                _ => throw new InvalidOperationException(
                    $"No connection factory registered for provider '{_providerAccessor.Provider}'.")
            };
        }
    }
}
