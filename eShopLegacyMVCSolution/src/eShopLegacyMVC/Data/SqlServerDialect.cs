using System.Data.Common;
using Microsoft.Data.SqlClient;

namespace eShopLegacyMVC.Data
{
    /// <summary>SQL Server dialect implementation.</summary>
    public sealed class SqlServerDialect : ISqlDialect
    {
        /// <inheritdoc/>
        /// <remarks>
        /// NEXT VALUE FOR is ANSI SQL standard (supported by SQL Server 2012+).
        /// The sequence is unschema-qualified; the default schema (dbo) resolves it.
        /// </remarks>
        public string NextSequenceValueSql(string sequenceName) =>
            $"SELECT NEXT VALUE FOR {sequenceName}";

        /// <inheritdoc/>
        /// <remarks>
        /// Uses sys.sequences to make the DDL idempotent.
        /// Matches the original sequence parameters: bigint, start 1, increment 10, max cache.
        /// The sequence name is an internal constant, never user-supplied.
        /// </remarks>
        public string CreateHiLoSequenceSql(string sequenceName) =>
            $"IF NOT EXISTS (SELECT 1 FROM sys.sequences WHERE name = N'{sequenceName}') " +
            $"CREATE SEQUENCE [{sequenceName}] AS bigint " +
            $"START WITH 1 INCREMENT BY 10 " +
            $"MINVALUE -9223372036854775808 MAXVALUE 9223372036854775807 CACHE 10;";

        /// <inheritdoc/>
        public bool IsUniqueConstraintViolation(DbException ex)
        {
            // SQL Server: 2627 = unique constraint violation, 2601 = duplicate key row
            var sqlEx = ex as SqlException ?? ex?.InnerException as SqlException;
            return sqlEx != null && (sqlEx.Number == 2627 || sqlEx.Number == 2601);
        }
    }
}
