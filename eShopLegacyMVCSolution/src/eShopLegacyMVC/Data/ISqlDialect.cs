using System.Data.Common;

namespace eShopLegacyMVC.Data
{
    /// <summary>
    /// Per-engine SQL fragments and behaviours. Extend only as the codebase actually requires.
    /// Register the correct implementation as a singleton via DI.
    /// </summary>
    public interface ISqlDialect
    {
        // ── Sequence helpers ──────────────────────────────────────────────────────

        /// <summary>
        /// Returns a SELECT statement that yields one row with the next value from the named sequence.
        /// Both SQL Server and PostgreSQL 14+ support the ANSI standard NEXT VALUE FOR syntax,
        /// so both implementations return the same SQL; the method exists to keep the dialect as the
        /// single source of truth and to make per-engine customisation possible later.
        /// </summary>
        string NextSequenceValueSql(string sequenceName);

        /// <summary>
        /// Returns idempotent DDL that creates a HiLo sequence for the given name if it does not
        /// already exist. Uses the engine's own syntax because CREATE SEQUENCE DDL is not portable.
        /// </summary>
        string CreateHiLoSequenceSql(string sequenceName);

        // ── Exception classification ──────────────────────────────────────────────

        /// <summary>
        /// Returns true when <paramref name="ex"/> represents a unique-constraint violation
        /// (SQL Server: error 2627/2601; PostgreSQL: SQLSTATE 23505).
        /// Use this instead of catching engine-specific exception types in shared code.
        /// </summary>
        bool IsUniqueConstraintViolation(DbException ex);
    }
}
