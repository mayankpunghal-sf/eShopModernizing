using System.Data.Common;
using Npgsql;

namespace eShopLegacyMVC.Data
{
    /// <summary>PostgreSQL dialect implementation.</summary>
    public sealed class PostgreSqlDialect : ISqlDialect
    {
        /// <inheritdoc/>
        /// <remarks>
        /// NEXTVAL is PostgreSQL-specific sequence syntax (SELECT NEXTVAL('name')).
        /// NEXT VALUE FOR is T-SQL only and is not supported by PostgreSQL.
        /// The sequence is unschema-qualified; the default search_path (public) resolves it.
        /// </remarks>
        public string NextSequenceValueSql(string sequenceName) =>
            $"SELECT NEXTVAL('{sequenceName}')";

        /// <inheritdoc/>
        /// <remarks>
        /// PostgreSQL CREATE SEQUENCE syntax. IF NOT EXISTS makes the DDL idempotent.
        /// No schema prefix is used; the sequence lives in the search_path default (public).
        /// PostgreSQL sequences do not support the CACHE keyword without a value; omitting it
        /// uses the engine default (1), which is fine for correctness.
        /// </remarks>
        public string CreateHiLoSequenceSql(string sequenceName) =>
            $"CREATE SEQUENCE IF NOT EXISTS {sequenceName} AS bigint " +
            $"START WITH 1 INCREMENT BY 10;";

        /// <inheritdoc/>
        public bool IsUniqueConstraintViolation(DbException ex)
        {
            // PostgreSQL SQLSTATE 23505 = unique_violation
            var pgEx = ex as NpgsqlException ?? ex?.InnerException as NpgsqlException;
            return pgEx?.SqlState == "23505";
        }
    }
}
