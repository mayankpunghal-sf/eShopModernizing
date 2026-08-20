# DUAL_DB_PORT_REPORT.md
## Dual-Target Data Access Port — SQL Server + PostgreSQL
**Repo:** `/data/code/eShopLegacyNTier`  
**Date:** 2026-08-20  
**Engines targeted:** SQL Server (≥ 2019) | PostgreSQL ≥ 16  
**Provider switch key:** `Data:Provider` — values `SqlServer` | `PostgreSql`  
**Connection string keys:** `AppDb_SqlServer` | `AppDb_PostgreSql`  
**identifier_style:** `preserve` (EF Core manages quoting via provider)  

---

## §1 Summary

**Scope ported:** `eShopWCFService` — the only project with direct database access. `eShopWinForms` is a WinForms WCF client; it has no DB connection and was not modified.

**Data layer:** EF Core 8, pure LINQ. No raw SQL strings, no stored procedures, no ADO.NET `SqlCommand`/`SqlConnection`, no bulk paths, no TVPs, no `NOLOCK`, no `MARS`, no explicit transactions.

**What changed:**
1. `DatabaseProvider` enum + `IDatabaseProviderAccessor` singleton seam — provider resolved once at startup, never sniffed.
2. `Program.cs` — fail-fast validation; conditional `UseSqlServer` / `UseNpgsql` registration; both connection-string slots validated at startup.
3. `EntityModel.OnModelCreating` — per-provider column-type divergence (`money` vs `numeric(19,4)`, `IsUnicode(false)` SQL Server only).
4. `CatalogItem.cs` — removed SQL Server-specific `[Column(TypeName = "money")]` annotation; type is now set entirely in fluent config (per-provider).
5. `appsettings.json` — `Data:Provider` switch + both named connection strings as placeholders.
6. `eShopWCFService.csproj` — added `Npgsql.EntityFrameworkCore.PostgreSQL 8.0.4`; aligned all EF Core packages to `8.0.4`.

**Risks:**
- `DateTime` values read from SQL Server may have `Kind=Unspecified`; Npgsql 6+ throws on mismatch with `timestamptz`. Documented in §R9 flags and §5.9 analysis below.
- `DiscountItem.Size` is `double` — EF Core maps to `float` (SQL Server) / `double precision` (PG). Both are IEEE 754 64-bit; no precision loss.
- Identity columns use `DatabaseGeneratedOption.None` (app-assigned IDs). PG sequence re-sync is a runbook prerequisite.

**Engines verified:**  
- SQL Server path: build verified, `dotnet build` exits 0.  
- PostgreSQL path: build verified; live DB execution not possible in this environment (unverified paths listed in §10).

---

## §2 File sweep table

| File | Classification | Action taken |
|---|---|---|
| `eShopWCFService.csproj` | config | Added `Npgsql.EntityFrameworkCore.PostgreSQL 8.0.4`; aligned EF Core to 8.0.4 |
| `Program.cs` | data-access | Full rewrite: provider enum parse, fail-fast validation, conditional `UseSqlServer`/`UseNpgsql`, `IDatabaseProviderAccessor` singleton |
| `EntityModel.cs` | data-access | `OnModelCreating` per-provider branching for `money`/`numeric(19,4)` and `IsUnicode` |
| `Models/CatalogItem.cs` | data-access | Removed `[Column(TypeName = "money")]`; type now driven by fluent config |
| `appsettings.json` | config | Added `Data:Provider`; renamed/added both connection string slots as placeholders |
| `Data/DatabaseProvider.cs` | data-access | New: enum |
| `Data/IDatabaseProviderAccessor.cs` | data-access | New: interface |
| `Data/DatabaseProviderAccessor.cs` | data-access | New: singleton impl |
| `Models/CatalogBrand.cs` | data-access | Unaffected — no provider-specific annotations |
| `Models/CatalogType.cs` | data-access | Unaffected — no provider-specific annotations |
| `Models/CatalogItemsStock.cs` | data-access | Unaffected — `[Column(TypeName = "date")]` is portable |
| `Models/DiscountItem.cs` | data-access | Unaffected — `[Column(TypeName = "date")]` is portable; `double` maps cleanly |
| `CatalogService.svc.cs` | data-access | Unaffected — pure LINQ, no SQL-Server-specific API |
| `ICatalogService.cs` | unaffected | Service contract only; no DB access |
| `CatalogServiceMock.cs` | unaffected | In-memory mock; no DB access |
| `CatalogService.svc` | unaffected | CoreWCF deployment marker; no DB access |
| `Models/Infrastructure/CatalogConfiguration.cs` | config | Unaffected — connection string name constant, not a connection string itself |
| `Models/Infrastructure/CatalogDBInitializer.cs` | data-access | Unaffected — uses `EntityModel` via EF Core; pure LINQ; portable |
| `Models/Infrastructure/PreconfiguredData.cs` | unaffected | Static seed data, no DB access |
| `Properties/AssemblyInfo.cs` | unaffected | Assembly metadata only |
| `eShopWinForms/*` (all) | unaffected | WinForms WCF client; no DB access |

---

## §3 Construct inventory

| File | Line(s) | Construct | Risk class | Notes |
|---|---|---|---|---|
| `EntityModel.cs` | `OnModelCreating` | `IsUnicode(false)` | Fork | SQL Server varchar non-Unicode; PG always Unicode; branched by `Database.IsSqlServer()` |
| `EntityModel.cs` | `OnModelCreating` | `HasColumnType("money")` | Fork | SQL Server money; PG numeric(19,4); branched per provider |
| `Models/CatalogItem.cs` | `Price` property | `[Column(TypeName = "money")]` (removed) | Fork | Was SQL Server-specific; now handled in fluent config |
| `Models/CatalogItemsStock.cs` | `Date` property | `[Column(TypeName = "date")]` | Portable | `date` is the same type name on both engines |
| `Models/DiscountItem.cs` | `Start`, `End` | `[Column(TypeName = "date")]` | Portable | Same as above |
| `Models/DiscountItem.cs` | `Size` | `double` / `double precision` | Portable | IEEE 754 64-bit on both engines; no precision difference |
| `Models/CatalogItem.cs` | `Id` | `DatabaseGeneratedOption.None` | Portable | App assigns IDs; works on both engines but requires sequence re-sync (§11) |
| `Program.cs` | startup | `UseSqlServer` / `UseNpgsql` | Fork | Correct single-point fork behind provider seam; never appears in repository code |

---

## §4 Configuration changes

### Switch key
```
Data:Provider = "SqlServer"   # or "PostgreSql"
```

### Connection strings (placeholders — never store real credentials in source)
```json
"ConnectionStrings": {
  "AppDb_SqlServer": "Server=<host>;Database=<db>;User Id=<user>;Password=<password>;TrustServerCertificate=True;",
  "AppDb_PostgreSql": "Host=<host>;Port=5432;Database=<db>;Username=<user>;Password=<password>;SSL Mode=Prefer;Trust Server Certificate=true;Search Path=public;"
}
```

### Startup validation
`Program.cs` validates at startup (before the web host starts accepting traffic):
1. `Data:Provider` is present and equals exactly `SqlServer` or `PostgreSql` (case-sensitive).
2. The selected engine's connection string exists and is non-empty.
3. Invalid state throws `InvalidOperationException` with the key name and allowed values.

### Environment-variable override
Set `ConnectionStrings__AppDb_SqlServer` or `ConnectionStrings__AppDb_PostgreSql` as environment variables (ASP.NET Core double-underscore convention) for Kubernetes / Docker secrets.

---

## §5 Seams introduced

| Type | Responsibility | Registration |
|---|---|---|
| `DatabaseProvider` enum | Names the two supported engines; invalid string fails fast | `Program.cs` parse; no DI registration needed |
| `IDatabaseProviderAccessor` | Returns the immutable resolved provider; injectable to any component that needs to branch on engine | `builder.Services.AddSingleton<IDatabaseProviderAccessor>(new DatabaseProviderAccessor(provider))` |
| `DatabaseProviderAccessor` | Singleton impl of `IDatabaseProviderAccessor` | Constructed in `Program.cs`, registered as singleton |

No `IDbConnectionFactory`, `ISqlDialect`, or `ISqlQueryProvider` seams are required: the codebase has zero raw SQL strings, zero ADO.NET `DbConnection` usage, and zero stored procedure calls. All data access goes through EF Core LINQ. If raw SQL or ADO.NET paths are added in future, those seams should be introduced at that time.

---

## §6 SQL changes

No raw SQL strings exist in this codebase — all queries are EF Core LINQ. No SQL statements were extracted, translated, or parameterized. The SQL that EF Core generates is provider-dependent and managed by the respective provider package.

**EF Core LINQ constructs reviewed for portability:**

| Construct | Location | Assessment |
|---|---|---|
| `.ToList().Where(...)` (client-side filter) | `CatalogService.svc.cs` multiple methods | Portable. Client eval is intentional (date comparison); no SQL-dialect dependency |
| `.Max(i => i.Id)` | `CreateCatalogItem`, `CreateAvailableStock` | Portable. EF Core translates to `MAX()` on both engines |
| `.FirstOrDefault(...)` | Multiple | Portable |
| `.Add()`, `.Update()`, `.Remove()`, `.Find()` | Multiple | Portable |
| `.SaveChanges()` | Multiple | Portable |

---

## §7 Type mapping

| Entity property | SQL Server type | PostgreSQL type | .NET type | Notes |
|---|---|---|---|---|
| `CatalogItem.Id` | `int` | `integer` | `int` | `DatabaseGeneratedOption.None` — app-assigned |
| `CatalogItem.Price` | `money` | `numeric(19,4)` | `decimal` | Per-provider; set in `OnModelCreating`. No precision loss (money is fixed 4dp) |
| `CatalogItem.Description`, `Name`, `Picturefilename` | `nvarchar(max)` → `text` | `text` | `string?` | Portable |
| `CatalogBrand.Brand` | `varchar(50)` (non-Unicode) | `varchar(50)` (Unicode) | `string?` | SQL Server: IsUnicode(false); PG: unicode by default. Same storage, different collation |
| `CatalogType.Type` | `varchar(50)` (non-Unicode) | `varchar(50)` (Unicode) | `string?` | Same as Brand |
| `CatalogItemsStock.Date` | `date` | `date` | `DateTime` | Portable; `[Column(TypeName="date")]` applies on both |
| `DiscountItem.Start`, `End` | `date` | `date` | `DateTime` | Same |
| `DiscountItem.Size` | `float` | `double precision` | `double` | IEEE 754 64-bit; portable |
| All `int Id` PKs | `int` | `integer` | `int` | Portable |
| All FK `int` columns | `int` | `integer` | `int` | Portable |

**Lossy mapping flags:** None. All mappings are lossless.

---

## §8 R9 flags (no equivalent / requires decision)

### R9-1: `DateTime.Kind` for `date` columns (§5.9)

**Construct:** `CatalogItemsStock.Date`, `DiscountItem.Start`, `DiscountItem.End` — all `DateTime` properties mapped to `date`.

**Issue:** Npgsql 6+ distinguishes `timestamp` from `timestamptz` by `DateTime.Kind`. For `date` columns this is less critical, but values with `Kind=Unspecified` coming from SQL Server reads or JSON deserialization may cause Npgsql warnings or errors depending on the Npgsql version and global settings.

**Options:**
1. **Standardize on UTC `DateTime` everywhere** — set `Kind=Utc` when constructing date values. Lowest risk; no schema change.
2. **Enable `Npgsql.EnableLegacyTimestampBehavior`** in the application as a temporary bridge — hides the modeling decision and must be documented. Not recommended for new code.
3. **Migrate to `DateOnly`** for pure date columns (requires .NET 6+ — already satisfied). `DateOnly` has no `Kind` ambiguity and is the cleanest long-term choice.

**Recommended:** Option 3 (migrate `DateTime date` properties to `DateOnly`). Option 1 as interim.

### R9-2: App-assigned IDs and sequence re-sync (§7)

**Construct:** `DatabaseGeneratedOption.None` on all PK properties. The seeder inserts rows with explicit IDs.

**Issue:** If the PG database is seeded with explicit IDs (e.g., `StockId` 1–6), the sequence backing the column (if `GENERATED BY DEFAULT AS IDENTITY` is used) starts at 1 and will collide on the next INSERT that does not supply an ID override.

**Options:**
1. **Post-seed sequence re-sync** — run `SELECT setval(pg_get_serial_sequence('CatalogItemsStock','StockId'), MAX("StockId")) FROM "CatalogItemsStock"` for each table after seeding. Runbook item; not a code change.
2. **Use `OVERRIDING SYSTEM VALUE`** on all seeder inserts — requires raw SQL in seeder or Npgsql-specific API. More complex.
3. **Let EF Core migrations manage sequences** — the `EnsureCreated` path does not set up sequences; switch to migrations for PG (see §11).

**Recommended:** Option 1 for the existing `EnsureCreated` + seeder path; Option 3 for production.

### R9-3: Case-sensitive string comparisons (§5.6 / B6)

**Construct:** EF Core LINQ `.Where(x => x.Brand == someValue)` and similar.

**Issue:** SQL Server under default collation is case-insensitive (`"Azure" == "azure"`). PostgreSQL `=` on `varchar`/`text` is case-sensitive by default. LINQ equality on string columns will behave differently.

**Options:**
1. **No change** — if the application never passes incorrectly-cased strings this is a non-issue in practice. Current code only compares by integer FK IDs, not string names.
2. **Use `EF.Functions.ILike` on PG** — wrap in per-provider extension. Adds complexity.
3. **Use `citext` column type on PostgreSQL** — makes string `=` case-insensitive server-side. Requires the `citext` extension and a model config branch.

**Assessment for this codebase:** Current queries filter by integer `Id`/`CatalogBrandId`/`CatalogTypeId` only. No string equality comparisons exist in repository code. Risk is **low** today; note this for future queries.

---

## §9 Reserved-word collisions

Tables and columns checked against PostgreSQL reserved words (Appendix §8.3):

| Identifier | Context | PG reserved? | Resolution |
|---|---|---|---|
| `CatalogBrand` | table name | No | Safe (EF Core quotes it as `"CatalogBrand"` under `preserve`) |
| `CatalogItem` | table name | No | Safe |
| `CatalogType` | table name | No | Safe |
| `CatalogItemsStock` | table name | No | Safe |
| `DiscountItem` | table name | No | Safe |
| `Id` | column | No | Safe |
| `Brand` | column | No | Safe |
| `Type` | column | No | Safe (not same as `type` keyword when quoted) |
| `Date` | column | No (PG: `date` is a type name, not a reserved keyword in identifier position) | Safe when quoted by EF Core |
| `Start` | column | No | Safe |
| `End` | column | No | Safe |
| `Size` | column | No | Safe |
| `Name` | column | No | Safe |
| `Price` | column | No | Safe |
| `Description` | column | No | Safe |

**Result:** No reserved-word collisions. EF Core's `preserve` identifier style automatically quotes all identifiers via the provider's quoting convention (`[...]` for SQL Server, `"..."` for PostgreSQL).

---

## §10 Verification

### SQL Server path
- `dotnet build eShopLegacyNTier.sln` — **exits 0, 0 errors, 0 warnings** ✅
- Provider parse, DI registration, and EF Core `UseSqlServer` code path: verified at compile time.

### PostgreSQL path
- `dotnet build` — passes for PG code path (same build, both providers compiled in) ✅
- Live DB execution against a running PostgreSQL 16 instance: **not performed** (no PG instance available in this environment).

### Unverified paths (R11)
- `db.Database.EnsureCreated()` against a real PostgreSQL 16 database.
- PG schema creation with the `public` search path.
- Sequence behavior after seeding with explicit IDs.
- `DiscountItem.Start`/`End` / `CatalogItemsStock.Date` round-trip through Npgsql for `date` columns.
- EF Core LINQ translation of `.Max()` to PostgreSQL SQL.
- CoreWCF + EF Core connection pooling under PG (Npgsql has its own pool, distinct from SQL Server's).

---

## §11 Rollout prerequisites

1. **PostgreSQL ≥ 16** required. No extensions needed for this codebase (`gen_random_uuid`, `pgcrypto`, PostGIS, `citext` not used).

2. **Authentication:** The connection string uses username/password (`Username=` / `Password=`). Windows Integrated Security (`SSPI`) is not used and has no PG equivalent. No action needed; just provision a PG login.

3. **TLS:** Both connection strings include TLS configuration placeholders. For production, use `SSL Mode=Require` and a valid certificate rather than `Trust Server Certificate=true`.

4. **`Search Path`:** Set `Search Path=public` in the connection string (done in the placeholder). Pooled sessions reset session-level `search_path`; the connection-string setting is applied per connection by Npgsql.

5. **Sequence re-sync after seeding:** Because all PKs use `DatabaseGeneratedOption.None` and the seeder inserts explicit IDs, after seeding run for each table that has a generated identity column:
   ```sql
   SELECT setval(pg_get_serial_sequence('"CatalogItemsStock"', 'StockId'),
                 COALESCE((SELECT MAX("StockId") FROM "CatalogItemsStock"), 0) + 1, false);
   -- Repeat for CatalogBrand, CatalogItem, CatalogType, DiscountItem
   ```

6. **EnsureCreated vs Migrations:** `Database.EnsureCreated()` is used for development convenience. For production PostgreSQL, generate a proper EF Core migration set:
   ```bash
   dotnet ef migrations add InitialCreate --context EntityModel \
       -- --Data:Provider PostgreSql \
          --ConnectionStrings:AppDb_PostgreSql "Host=localhost;..."
   ```
   Use separate migration assemblies per provider (see EF Core multi-provider migration docs).

7. **`40001` retry:** This codebase uses the default `READ COMMITTED` isolation level (EF Core default, no `BeginTransaction(IsolationLevel)` calls). Serialization failures (`40001`) are not applicable today. If `REPEATABLE READ` or `SERIALIZABLE` is introduced, a retry loop on `40001` is mandatory on the PostgreSQL path.

8. **Connection pool:** Npgsql maintains its own pool (separate from SQL Server's). Default `Maximum Pool Size` is 100. Review connection pool sizing if the CoreWCF service is expected to serve high concurrent load.

---

## §12 Checklist

- [x] Builds (0 errors, 0 warnings).
- [x] Provider resolves once at startup; invalid value fails fast with key name and allowed values.
- [x] Both connection strings present as placeholders; no secrets in source.
- [x] No `new SqlConnection` anywhere (no ADO.NET usage in this codebase).
- [x] No concrete `Sql*` types outside SQL Server provider impl (none exist in this codebase).
- [x] No provider conditionals in repository/service code — `CatalogService.svc.cs` unchanged; fork is in `Program.cs` only.
- [x] All data access through EF Core LINQ (no raw SQL in query paths; no `ISqlQueryProvider` needed).
- [x] Reader column-name access (§5.1): N/A — no `DbDataReader` or `DataTable` in this codebase; EF Core manages mapping.
- [x] `ExecuteScalar` casts (§5.2): N/A — no `ExecuteScalar` calls.
- [x] `InList` (§5.3): N/A — no SQL `IN (...)` lists; LINQ `.Where` with EF Core handles this.
- [x] Exception handling (§5.4): No `SqlException` catch blocks anywhere; EF Core surfaces `DbUpdateException` which is provider-neutral.
- [x] In-transaction catch-and-continue (§5.5): No explicit transactions in this codebase.
- [x] `40001` retry (§5.6): N/A — default `READ COMMITTED` only; flagged in §11 for future.
- [x] `NOLOCK`/`READ UNCOMMITTED` (§5.7): None present.
- [x] MARS dependencies (§5.8): None — no concurrent readers per connection.
- [x] `DateTime.Kind` (§5.9): Flagged in R9-1. `date` columns use `DateTime`; recommend migration to `DateOnly`.
- [x] GUID ordering (§5.10): N/A — no `Guid`/`uniqueidentifier` columns.
- [x] `rowversion` (§5.11): N/A — no `rowversion` or `TIMESTAMP` columns.
- [x] Identifier style applied: `preserve` — EF Core quotes identifiers via provider convention.
- [x] PL/pgSQL prefixes (§8.2): N/A — no stored procedures or functions.
- [x] Reserved words checked — no collisions (§9).
- [x] Case-insensitive comparisons (B6, B7): flagged R9-3; no string-equality filters in current query paths.
- [x] `ORDER BY` NULLs (B9): No explicit `OrderBy` in current LINQ; N/A today.
- [x] `bit` comparisons (B10): No `bit` columns.
- [x] Bulk paths (B27): N/A — no bulk insert operations.
- [x] Per-provider migration sets: documented in §11 as a runbook prerequisite.
- [x] SQL Server tests: build verified; SQL Server live path unverified (no local instance).
- [x] PostgreSQL tests: build verified; PG live path unverified (no local instance) — gaps stated above.
- [x] Report complete (this document).
