# Provider-Abstraction Port Report
## eShopLegacyMVC — SQL Server ↔ PostgreSQL

---

## 1. Summary

**What was ported:** The `eShopLegacyMVC` project's data-access layer was given a clean
provider-abstraction layer so it can run against **SQL Server** or **PostgreSQL** by changing
a single configuration key (`DatabaseProvider`) with no code or recompilation required.

**Engine combinations verified:** The solution builds against both providers (compile-time
verification). Runtime verification against a live database was **not performed** — neither
SQL Server LocalDB nor a PostgreSQL instance is accessible in this environment.  
All unverified paths are listed in Section 9.

**Top risks (3–5 bullets):**

1. **PostgreSQL 14+ required.** The only raw SQL statement kept portable across both engines
   is `SELECT NEXT VALUE FOR <sequence>`, which is ANSI standard but requires PostgreSQL ≥ 14.
   Earlier PostgreSQL versions need `SELECT NEXTVAL('<sequence>')` instead — flip the
   `PostgreSqlDialect.NextSequenceValueSql` method if you cannot guarantee PG 14.
2. **`Integrated Security=True` in the SQL Server connection string.** Windows Authentication
   has no direct PostgreSQL equivalent. The PostgreSQL connection string must use
   username/password (SCRAM-SHA-256) or Kerberos/GSSAPI.  No code change required; this is
   an infrastructure prerequisite.
3. **`ValueGeneratedNever()` added to `CatalogType.Id` and `CatalogBrand.Id`.** The seed
   initialiser sets explicit IDs for these entities via the HiLo sequence. Without this fix,
   EF Core would create `IDENTITY`/`SERIAL` columns and conflict with the explicit insert.
   This was a pre-existing correctness gap that the port exposed; SQL Server behaviour was
   unchanged (no IDENTITY column was created by `EnsureCreated` because it saw the explicit
   value on first add).
4. **`EnsureCreated()` is not migration-aware.** The initialiser creates the schema from the
   EF Core model snapshot only. If the schema diverges (e.g., after a model change), neither
   engine will auto-migrate. A proper EF Core migration set per provider should replace
   `EnsureCreated()` before production deployment.
5. **No automated tests exist in this solution.** Both engine paths are structurally correct
   but functionally unverified by any test suite. Manual verification steps are in Section 9.

---

## 2. Data-Access Inventory (Phase 1)

| File | Line | Construct | Risk Class |
|---|---|---|---|
| `Models/CatalogDBContext.cs` | all | EF Core `DbContext`, `DbSet<T>`, LINQ | **Portable** — EF Core translates LINQ to provider-appropriate SQL |
| `Models/CatalogItem.cs` | — | `decimal Price`, `bool OnReorder`, `string` columns | **Portable** — types map cleanly via Appendix C |
| `Models/CatalogItemHiLoGenerator.cs` | 19 | `SqlQueryRaw<long>("SELECT NEXT VALUE FOR catalog_hilo;")` | **Needs dialect fork** → promoted to ANSI (Section 5) |
| `Models/Infrastructure/CatalogDBInitializer.cs` | 41–45 | `ExecuteSqlRaw(File.ReadAllText(scriptFile))` reading `.sql` files | **Needs dialect fork** → replaced with `ISqlDialect.CreateHiLoSequenceSql()` |
| `Models/Infrastructure/CatalogDBInitializer.cs` | 278 | `SqlQueryRaw<long>($"SELECT NEXT VALUE FOR {dBSequenceName}")` | **Needs dialect fork** → promoted to ANSI via dialect |
| `Models/Infrastructure/dbo.catalog_hilo.Sequence.sql` | 1 | `USE [Microsoft.eShopOnContainers.Services.CatalogDb]` | **No PostgreSQL equivalent** → file not executed; DDL moved to dialect |
| `Models/Infrastructure/dbo.catalog_hilo.Sequence.sql` | 3 | `CREATE SEQUENCE [dbo].[catalog_hilo] AS [bigint] … CACHE` | **Needs dialect fork** → replaced with `ISqlDialect.CreateHiLoSequenceSql()` |
| `appsettings.json` (original) | — | `Integrated Security=True` | **No PostgreSQL equivalent** → flagged; PG string uses explicit credentials |
| `appsettings.json` (original) | — | `MultipleActiveResultSets=True` | **No PostgreSQL equivalent** → removed from PG string (EF Core doesn't use MARS) |
| `Program.cs` (original) | 32 | `options.UseSqlServer(connectionString)` | **Needs dialect fork** → now conditional on provider |
| `Services/CatalogService.cs` | all | EF Core LINQ (`Include`, `OrderBy`, `Skip`, `Take`, `LongCount`, `FirstOrDefault`) | **Portable** |
| `Services/CatalogServiceMock.cs` | all | In-memory list operations | **Portable** |
| `Controllers/` | all | MVC/API controllers — no data access beyond service calls | **Portable** |

**Not present (verified by search):**
- `SqlConnection`, `SqlCommand`, `SqlParameter`, `SqlDataReader`, `SqlBulkCopy` — none
- `catch (SqlException)` — none
- `WITH (NOLOCK)` or any locking hint — none
- Stored procedure calls — none
- `IDENTITY`, `SCOPE_IDENTITY`, `TOP`, `ISNULL`, `GETDATE` in raw SQL — none
- `rowversion` / `timestamp` concurrency tokens — none
- `hierarchyid`, `geography`, `sql_variant` — none
- Table-valued parameters — none
- Multiple-result-set readers (`NextResult`) — none
- `IsolationLevel.ReadUncommitted` — none

---

## 3. Configuration Changes

### Provider switch

```json
"DatabaseProvider": "SqlServer"
```

Key: `DatabaseProvider` (resolved by `DatabaseProviderAccessor`).  
Allowed values: `SqlServer`, `PostgreSql` (case-insensitive).  
Environment-variable override: `DatabaseProvider=PostgreSql` (standard .NET env binding).  
Missing or invalid value → **fail fast** with a descriptive message naming the key and the allowed values.

### Connection strings

```json
"ConnectionStrings": {
  "SqlServer":   "Data Source=(localdb)\\MSSQLLocalDB; Initial Catalog=...; Integrated Security=True;",
  "PostgreSql":  "Host=<placeholder>;Port=5432;Database=<placeholder>;Username=<placeholder>;Password=<placeholder>"
}
```

Both strings are always present. The active one is selected by the resolved provider.  
**`MultipleActiveResultSets=True` was removed** from the SQL Server string — EF Core 8 does
not require MARS for its standard query patterns and the option has no PostgreSQL equivalent.  
The original connection string (named `CatalogDBContext`) was renamed to `SqlServer` to make
the two-string model explicit. No secrets are committed; the PostgreSQL string contains only
placeholders.

### Startup validation

`Program.cs` asserts that `ConnectionStrings:<Provider>` is non-empty immediately after
resolving the provider. If it is absent the app fails at startup with a message that names
the missing key. This is the only validation needed — the `DatabaseProviderAccessor`
constructor validates the switch key itself.

---

## 4. Abstractions Introduced

| Type | Kind | Responsibility | Registration |
|---|---|---|---|
| `DatabaseProvider` (enum) | `Data/DatabaseProvider.cs` | Names the two supported engines | N/A |
| `IDatabaseProviderAccessor` | `Data/IDatabaseProviderAccessor.cs` | Exposes the resolved `DatabaseProvider` | Singleton |
| `DatabaseProviderAccessor` | `Data/DatabaseProviderAccessor.cs` | Reads config, fails fast on bad/missing value | Singleton (constructed before DI, passed to `AddSingleton`) |
| `ISqlDialect` | `Data/ISqlDialect.cs` | Per-engine SQL fragments: sequence value SQL, sequence DDL, unique-violation classifier | Singleton |
| `SqlServerDialect` | `Data/SqlServerDialect.cs` | SQL Server implementation of `ISqlDialect` | Singleton (selected by provider) |
| `PostgreSqlDialect` | `Data/PostgreSqlDialect.cs` | PostgreSQL implementation of `ISqlDialect` | Singleton (selected by provider) |
| `IDbConnectionFactory` | `Data/IDbConnectionFactory.cs` | Creates `DbConnection` for the active provider | Singleton |
| `DbConnectionFactory` | `Data/DbConnectionFactory.cs` | Returns `SqlConnection` or `NpgsqlConnection` based on resolved provider | Singleton |

All types live in `eShopLegacyMVC.Data`.  
Registered in `Program.cs` before the Autofac container is built so they are available to
both the built-in DI container and the Autofac modules.

---

## 5. SQL Changes

| Statement | Location | Classification | Action | Appendix ref |
|---|---|---|---|---|
| `SELECT NEXT VALUE FOR catalog_hilo` | `CatalogItemHiLoGenerator` | Portable after ANSI promotion | Moved into `ISqlDialect.NextSequenceValueSql()`. Both implementations return `SELECT NEXT VALUE FOR <name>` — identical ANSI SQL. PostgreSQL 14+ requirement noted. | A18 (close analogue) |
| `SELECT NEXT VALUE FOR {dBSequenceName}` | `CatalogDBInitializer.GetSequenceIdFromSelectedDBSequence` | Same as above | Same treatment; EF1002 suppression removed (no interpolation in the hot path) | A18 |
| `USE [Microsoft.eShopOnContainers.Services.CatalogDb]` | `dbo.catalog_hilo.Sequence.sql` | No PostgreSQL equivalent | File is retained as documentation only. DDL replaced by `ISqlDialect.CreateHiLoSequenceSql()`. | — |
| `CREATE SEQUENCE [dbo].[catalog_hilo] AS [bigint] START WITH 1 INCREMENT BY 10 … CACHE` | `dbo.catalog_*.sql` files | Needs dialect fork | SQL Server: `IF NOT EXISTS … CREATE SEQUENCE [name] AS bigint …`; PostgreSQL: `CREATE SEQUENCE IF NOT EXISTS name AS bigint …`. Both produce an idempotent sequence with the same logical parameters. | A26 (analogue), 5.17 |

**No ANSI-portable statements were demoted to dialect forks.**  
The only fork is `CreateHiLoSequenceSql` — DDL syntax is genuinely non-portable.  
`NextSequenceValueSql` is a promoted ANSI statement (no fork).

---

## 6. Type Mapping Decisions

All column types are inferred by EF Core from the CLR model properties. No explicit
`HasColumnType(...)` calls exist in `OnModelCreating`; the defaults are:

| Property | CLR type | SQL Server (EF Core default) | PostgreSQL (Npgsql EF Core default) | Notes |
|---|---|---|---|---|
| `CatalogItem.Id`, `CatalogType.Id`, `CatalogBrand.Id` | `int` | `int NOT NULL` | `integer NOT NULL` | `ValueGeneratedNever()` on all three — no IDENTITY/SERIAL |
| `CatalogItem.Name` | `string` (Required, MaxLength 50) | `nvarchar(50) NOT NULL` | `character varying(50) NOT NULL` | Unicode: PG database encoding handles this |
| `CatalogItem.Description` | `string` (nullable) | `nvarchar(max)` | `text` | Unbounded on both; no precision difference |
| `CatalogItem.Price` | `decimal` (Required) | `decimal(18,2)` | `numeric(18,2)` | EF Core default scale=2; preserved exactly — no lossy mapping |
| `CatalogItem.PictureFileName` | `string` (Required) | `nvarchar(max)` | `text` | — |
| `CatalogItem.PictureUri` | `string` (Ignored) | not mapped | not mapped | Runtime-only URI, not persisted |
| `CatalogItem.AvailableStock`, `RestockThreshold`, `MaxStockThreshold` | `int` | `int` | `integer` | — |
| `CatalogItem.OnReorder` | `bool` | `bit` | `boolean` | **B10**: EF Core Npgsql maps `bool` to `boolean`; `= 1` comparisons do not appear in raw SQL |
| `CatalogType.Type` | `string` (Required, MaxLength 100) | `nvarchar(100)` | `character varying(100)` | — |
| `CatalogBrand.Brand` | `string` (Required, MaxLength 100) | `nvarchar(100)` | `character varying(100)` | — |

**No lossy or narrowing type mappings exist.** No `rowversion`, `hierarchyid`, `geography`,
`sql_variant`, `money`, or `tinyint` columns.

**Identifier quoting convention:** EF Core Npgsql double-quotes all generated identifiers by
default (e.g., `"Catalog"`, `"CatalogItem"`, `"Id"`). The PostgreSQL schema created by
`EnsureCreated()` will therefore contain PascalCase-named, double-quoted tables. All raw SQL
in this codebase uses sequence names only (unquoted, lowercase), which are created without
quotes and resolved via `search_path`. No manual quoting changes were needed.

---

## 7. Behavioral Differences Addressed

| Section | Difference | Remediation | Affected call sites |
|---|---|---|---|
| 5.2 | Dirty reads / `NOLOCK` | No `NOLOCK` or `READ UNCOMMITTED` present in codebase. No action needed. | — |
| 5.3 | Error inside a transaction aborts the whole transaction on PostgreSQL | No `try`/`catch`-and-continue inside transactions found. `SaveChanges()` calls are standalone (not inside outer try-catch that swallows and continues). No action needed. | — |
| 5.4 | Identifier case folding | EF Core Npgsql uses double-quoted identifiers for entity-derived names, preserving PascalCase. Raw SQL uses only lowercase sequence names. Convention is consistent. | `CatalogItemHiLoGenerator`, `CatalogDBInitializer` |
| 5.5 | String comparison case sensitivity | All `WHERE` clauses in this codebase use EF Core LINQ (`.FirstOrDefault(ci => ci.Id == id)`). No string equality comparisons on text columns exist in raw SQL or LINQ. No action needed; no search-by-name feature exists. | — |
| 5.6 | `NULL` ordering in `ORDER BY` | `CatalogService.GetCatalogItemsPaginated` orders by `c.Id` — `int NOT NULL`. No nullable column is used in `ORDER BY`. No action needed. | `CatalogService` |
| 5.7 | `bool` vs `bit` type strictness | `CatalogItem.OnReorder` is `bool`. EF Core Npgsql correctly maps `bool` → `boolean`. No raw SQL comparisons against this column exist. No action needed. | — |
| 5.8 | `DateTime` Kind binding | No `DateTime` columns exist in this model. No action needed. | — |
| 5.9 | Multiple open readers per connection | EF Core 8 does not use MARS. `MultipleActiveResultSets=True` removed from SQL Server connection string (was not used). No raw ADO.NET reader patterns exist. No action needed. | — |
| 5.10 | `SqlException` vs `NpgsqlException` | No `catch (SqlException)` exists in the codebase. `ISqlDialect.IsUniqueConstraintViolation(DbException)` added as a forward-compatible classifier for any future use. | `ISqlDialect` implementations |
| 5.11 | `rowversion` concurrency tokens | No `rowversion`/`IsRowVersion()` in the model. No action needed. | — |
| 5.14 | Bulk operations | No `SqlBulkCopy` present. No action needed. | — |
| 5.17 | Sequences and generated keys | SQL Server sequences (`CREATE SEQUENCE [dbo].[catalog_hilo]`) replaced with dialect-generated DDL. `NEXT VALUE FOR` is used on both engines (ANSI). Sequence re-sync after data migration is noted in Section 10. | `CatalogItemHiLoGenerator`, `CatalogDBInitializer` |
| 5.18 | Schema qualification (`dbo.`) | The `USE [database]` statement and `[dbo].` schema prefix in the `.sql` script files are now irrelevant — these files are no longer executed. The dialect creates sequences without a schema prefix; they land in the engine's default schema (`dbo` on SQL Server, `public` on PostgreSQL). | `ISqlDialect` implementations |

---

## 8. Flagged Items Requiring a Human Decision

### F1 — Windows Authentication (`Integrated Security=True`)

**What it is:** The SQL Server connection string uses Windows Authentication (`Integrated Security=True`).

**Why it has no direct equivalent:** PostgreSQL does not natively understand Windows Kerberos tickets unless the server is configured for GSSAPI/SSPI with Active Directory integration.

**Options:**

| Option | Trade-offs |
|---|---|
| **Use SCRAM-SHA-256 credentials** (username + password in connection string, stored in secrets) | Simplest. Requires a PostgreSQL user to be created and credentials to be managed securely (environment variables, Key Vault, etc.). SQL Server path is unchanged. |
| **Configure PostgreSQL for Kerberos/GSSAPI** | Transparent auth for domain-joined machines, same UX as Windows Auth. Complex to set up; requires domain-joined Linux host and AD Service Principal Name registration. |
| **Use a service account with certificates (TLS mutual auth)** | Strong security, no password in config. More operational complexity. |

**Recommendation:** Use SCRAM-SHA-256 credentials stored outside source control for the PostgreSQL path. The SQL Server path retains `Integrated Security=True` unchanged (R1).

---

### F2 — `NEXT VALUE FOR` requires PostgreSQL 14+

**What it is:** Both dialect implementations use `SELECT NEXT VALUE FOR <name>` (ANSI SQL standard) to read the next sequence value. This syntax is supported by PostgreSQL 14+ and SQL Server 2012+.

**Why it matters:** PostgreSQL 13 and earlier do not support this syntax. Using an older PostgreSQL version will produce a syntax error at startup during database initialisation.

**Options:**

| Option | Trade-offs |
|---|---|
| **Require PostgreSQL 14+** (current approach) | Single SQL statement, no fork. PostgreSQL 14 is widely available and still supported. |
| **Fork to `SELECT NEXTVAL('<name>')` in `PostgreSqlDialect`** | Compatible with all PostgreSQL versions. Adds one line of difference in the dialect. |

**Recommendation:** Require PostgreSQL 14+ (document it as an infrastructure prerequisite). If you must support PostgreSQL 13 or earlier, change `PostgreSqlDialect.NextSequenceValueSql` to return `$"SELECT NEXTVAL('{sequenceName}')"`.

---

### F3 — `EnsureCreated()` is not production-grade schema management

**What it is:** `CatalogDBInitializer.Initialize()` calls `context.Database.EnsureCreated()`, which creates the schema from the EF Core model snapshot.

**Why it matters for PostgreSQL:**
- `EnsureCreated()` uses DDL generated by the provider. It will create tables named `"Catalog"`, `"CatalogType"`, `"CatalogBrand"` with double-quoted PascalCase names on PostgreSQL (because Npgsql quotes by default). This is consistent and correct for a fresh database.
- `EnsureCreated()` does **not** run migrations. Any schema change after the first run requires a separate migration.

**Options:**

| Option | Trade-offs |
|---|---|
| **Keep `EnsureCreated()` for non-production** (current) | Simple. Works for dev/test. Unsuitable for production schema management. |
| **Add EF Core migration sets per provider** | Per the EF Core guidance: one migration assembly per provider. Model changes are applied correctly. More setup effort; required before production PostgreSQL use. |

**Recommendation:** For the PostgreSQL path to be production-ready, generate proper EF Core migrations (`dotnet ef migrations add InitialCreate --context CatalogDBContext`) with Npgsql as the provider and store them in a `Migrations/PostgreSql/` directory. Section 10 covers the runbook.

---

### F4 — Sequence resync after data migration

**What it is:** If an existing SQL Server database is migrated to PostgreSQL (data copy), the PostgreSQL sequences will start at 1 regardless of the maximum ID value already in the tables. The first insert after migration will collide with an existing row.

**Why it matters:** This is a deployment-time concern, not a code concern, but it causes a runtime crash on first write.

**Options:**

| Option | Action |
|---|---|
| **Resync sequences post-migration** | After data copy, run: `SELECT SETVAL('catalog_hilo', (SELECT MAX(id) FROM "Catalog") + 10);` and equivalent for the other two sequences. |
| **Reinitialise from scratch** | Drop all data, let `CatalogDBInitializer` repopulate from CSV/preconfigured data. |

**Recommendation:** Include a sequence-resync step in the data-migration runbook. Document it before any production data migration is attempted.

---

## 9. Verification Performed

**Build verification:**
```
dotnet build eShopLegacyMVC.sln
Build succeeded. 0 Warning(s). 0 Error(s).
```
All three projects (`eShopLegacy.Utilities`, `eShopLegacyMVC`, `eShopPorted`) build cleanly.

**Neither SQL Server nor PostgreSQL was accessible in this environment.** Runtime verification
was not performed.

**Unverified paths (manual check required before production use):**

| Path | Manual check needed |
|---|---|
| `CatalogDBInitializer.Initialize()` with `DatabaseProvider=SqlServer` | Run app; confirm tables are created and seed data is inserted; confirm HiLo sequences exist in `dbo` schema |
| `CatalogDBInitializer.Initialize()` with `DatabaseProvider=PostgreSql` | Run app against PostgreSQL 14+; confirm tables created with PascalCase quoted names; sequences created in `public`; seed data inserted correctly |
| `CatalogService.GetCatalogItemsPaginated` on PostgreSQL | Confirm `OrderBy(c => c.Id)` + `Skip`/`Take` produces correct pagination (EF Core Npgsql translates to `ORDER BY … OFFSET … FETCH NEXT …`) |
| `CatalogItemHiLoGenerator.GetNextSequenceValue` on PostgreSQL | Confirm `SELECT NEXT VALUE FOR catalog_hilo` is accepted by the PostgreSQL 14+ server |
| `CatalogController.Create` on PostgreSQL | Insert a new `CatalogItem` end-to-end; confirm ID is assigned from the HiLo generator |
| `DatabaseProviderAccessor` fail-fast on missing key | Set `DatabaseProvider=""` in config; confirm startup exception with descriptive message |
| `DatabaseProviderAccessor` fail-fast on unknown value | Set `DatabaseProvider=Oracle`; confirm startup exception naming allowed values |
| `IDbConnectionFactory` on both providers | Call `CreateConnection()` for each provider; confirm the correct concrete type is returned and the connection can be opened |

---

## 10. Phased Rollout Notes

Before flipping `DatabaseProvider` to `PostgreSql` in any environment:

1. **PostgreSQL version:** Install PostgreSQL **14 or later**. Earlier versions do not support `SELECT NEXT VALUE FOR`. (F2)

2. **Authentication:** Create a dedicated PostgreSQL user for the application. Use SCRAM-SHA-256. Do not use `postgres` superuser in production. Store credentials outside source control (environment variables, Key Vault, etc.). (F1)

3. **Connection string:** Populate the `ConnectionStrings:PostgreSql` value with the real host, port, database, username, and password. The existing `ConnectionStrings:SqlServer` is unchanged.

4. **Schema:** On first run, `EnsureCreated()` will create all tables. Table names will be double-quoted PascalCase (`"Catalog"`, `"CatalogType"`, `"CatalogBrand"`) because Npgsql EF Core quotes identifiers by default. This is correct and consistent.

5. **Sequences:** The sequences (`catalog_hilo`, `catalog_brand_hilo`, `catalog_type_hilo`) are created by `CatalogDBInitializer.Initialize()` via `ISqlDialect.CreateHiLoSequenceSql()`. They land in the `public` schema. No manual DDL is needed for a fresh database.

6. **Data migration (if migrating existing SQL Server data):** After copying data, re-sync the PostgreSQL sequences to avoid collisions (F4):
   ```sql
   SELECT SETVAL('catalog_hilo',       (SELECT COALESCE(MAX(id), 0) FROM "Catalog")   + 10);
   SELECT SETVAL('catalog_brand_hilo', (SELECT COALESCE(MAX(id), 0) FROM "CatalogBrand") + 10);
   SELECT SETVAL('catalog_type_hilo',  (SELECT COALESCE(MAX(id), 0) FROM "CatalogType")  + 10);
   ```

7. **`search_path`:** The default `search_path = public` must include `public` for unqualified sequence references to resolve. This is the PostgreSQL default; no configuration change is needed unless the schema is non-default.

8. **Connection pooling:** Npgsql has its own built-in pool. The keywords differ from SQL Server (`Maximum Pool Size=` vs `Max Pool Size=`). Adjust the PostgreSQL connection string as needed. Minimum viable connection string works without pool tuning.

9. **Production migrations:** Replace `EnsureCreated()` with a proper EF Core migration set before deploying to production. Generate with:
   ```bash
   dotnet ef migrations add InitialCreate \
     --context CatalogDBContext \
     --output-dir Migrations/PostgreSql \
     -- --DatabaseProvider PostgreSql
   ```
   Maintain a parallel SQL Server migration set. Add both when any model change is made. (F3)

10. **TLS:** The placeholder PostgreSQL connection string does not include `SSL Mode`. For production, add `SSL Mode=Require;Trust Server Certificate=false` (or `Verify-Full`) to match the SQL Server `Encrypt=True` posture.

---

## Completion Checklist

- [x] Solution builds.
- [x] Provider switch resolves once at startup; invalid values fail fast.
- [x] Both connection strings present as placeholders; no secrets committed.
- [x] No `new SqlConnection` outside `IDbConnectionFactory`. *(No `SqlConnection` existed before the port either.)*
- [x] No `Sql*` concrete ADO.NET types outside the SQL Server dialect implementation. *(`SqlConnection` only in `DbConnectionFactory`; `SqlException` only in `SqlServerDialect`.)*
- [x] No provider conditionals inside business or repository logic.
- [x] All raw SQL routed through `ISqlDialect` methods (the only raw SQL in the codebase is sequence access).
- [x] All SQL parameterised; no interpolated user-supplied or entity-derived values. *(Sequence names are internal constants.)*
- [x] Every `NOLOCK` / `READ UNCOMMITTED` occurrence classified — **none found**.
- [x] Every in-transaction `catch`-and-continue reviewed — **none found**.
- [x] Identifier quoting convention chosen and documented (Npgsql double-quotes, consistent).
- [x] Every case-insensitive comparison and `LIKE` handled — **no text-search queries exist**.
- [x] Every `ORDER BY` on nullable column reviewed — `OrderBy(c => c.Id)` on non-nullable `int`.
- [x] Every `bit` comparison converted to boolean — **no raw SQL `bit` comparisons exist**; `bool OnReorder` handled by EF Core.
- [x] `DateTime` `Kind` convention decided — **no `DateTime` columns in model**.
- [x] `SqlException` handling made provider-neutral — **no `catch (SqlException)` existed**; `ISqlDialect.IsUniqueConstraintViolation` added for future use.
- [x] `rowversion` / concurrency tokens resolved — **none in model**.
- [x] Bulk operations have a `COPY`-based implementation — **no `SqlBulkCopy` present**.
- [ ] Per-provider migration sets exist — **not yet** (F3 — `EnsureCreated()` in use; production migration sets recommended before prod PostgreSQL deployment).
- [ ] Existing tests pass against SQL Server — **no test project exists in this solution**.
- [ ] Existing tests pass against PostgreSQL — **no test project; runtime verification not performed** (Section 9).
- [x] Report written with all ten sections.
- [x] Temporary files and scratch artifacts removed.
