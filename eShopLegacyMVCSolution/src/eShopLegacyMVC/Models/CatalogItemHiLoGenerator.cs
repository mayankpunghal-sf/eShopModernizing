using eShopLegacyMVC.Data;
using System.Linq;
using Microsoft.EntityFrameworkCore;

namespace eShopLegacyMVC.Models
{
    public class CatalogItemHiLoGenerator
    {
        private const int HiLoIncrement = 10;
        private const string CatalogItemSequenceName = "catalog_hilo";

        private int sequenceId = -1;
        private int remainingLoIds = 0;
        private readonly object sequenceLock = new object();

        private readonly ISqlDialect _dialect;

        public CatalogItemHiLoGenerator(ISqlDialect dialect)
        {
            _dialect = dialect;
        }

        public int GetNextSequenceValue(CatalogDBContext db)
        {
            lock (sequenceLock)
            {
                if (remainingLoIds == 0)
                {
                    // ISqlDialect.NextSequenceValueSql returns a provider-specific statement
                    // (e.g. SELECT NEXTVAL('name') on PostgreSQL, SELECT NEXT VALUE FOR name
                    // on SQL Server). The sequence name is a known constant, not user input.
                    var sql = _dialect.NextSequenceValueSql(CatalogItemSequenceName);
                    var result = db.Database.SqlQueryRaw<long>(sql).ToList();
                    sequenceId = (int)result[0];
                    remainingLoIds = HiLoIncrement - 1;
                    return sequenceId;
                }
                else
                {
                    remainingLoIds--;
                    return ++sequenceId;
                }
            }
        }
    }
}
