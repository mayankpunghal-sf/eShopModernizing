# eShopLegacyNTier — .NET Framework → .NET 8 Migration Summary

## Final Build Status

```
Build succeeded.
    0 Warning(s)
    0 Error(s)
```

Both projects in `eShopLegacyNTier.sln` build cleanly on .NET 8.

---

## Projects Migrated

### 1. eShopWCFService (net4.6.1 → net8.0)

**Role:** WCF service hosting a catalog API over basicHttpBinding, backed by SQL Server via Entity Framework.

**Changes made:**

| Area | Before | After |
|---|---|---|
| Project file | Legacy MSBuild XML (`ToolsVersion="15.0"`) | SDK-style `Microsoft.NET.Sdk.Web` |
| Target framework | `net461` | `net8.0` |
| EF version | Entity Framework 6 (`System.Data.Entity`) | EF Core 8 (`Microsoft.EntityFrameworkCore`) |
| WCF hosting | IIS `.svc` + `Web.config` `<system.serviceModel>` | CoreWCF 1.9.1 with `Program.cs` / `AddServiceEndpoint` |
| Service contract namespace | `System.ServiceModel` (`[ServiceContract]`) | `CoreWCF` (`[ServiceContract]`) |
| Configuration | `Web.config` | `appsettings.json` |
| DB initializer | `CreateDatabaseIfNotExists<EntityModel>` (EF6) | Static `CatalogDBInitializer.Seed()` + `EnsureCreated()` |
| EntityModel constructor | `base(connectionString)` EF6 pattern | `DbContextOptions<EntityModel>` for DI |

**Files created/updated:**
- `eShopWCFService.csproj` — full SDK-style rewrite
- `Program.cs` — new: CoreWCF hosting, DI wiring, DB seeding at startup
- `appsettings.json` — new: connection string configuration
- `ICatalogService.cs` — `using System.ServiceModel` → `using CoreWCF`
- `CatalogService.svc.cs` — EF Core migration (`EntityState`, `Update()`, injection-based constructor)
- `EntityModel.cs` — EF Core `DbContextOptions<T>` constructor, `ModelBuilder` fluent API
- `Models/Infrastructure/CatalogDBInitializer.cs` — removed EF6 base class; now a static seeder
- `Models/Infrastructure/CatalogConfiguration.cs` — removed `System.Web`; constant for connection string name
- `Models/Infrastructure/PreconfiguredData.cs` — removed `System.Web`; added explicit Ids for `DiscountItem`
- All model files — removed `System.Data.Entity.Spatial` and `System.Web` imports; added nullable annotations

**Note:** `CatalogServiceClient.cs` was excluded from compilation. It was never included in the original project's `<Compile>` items and uses `System.ServiceModel.ClientBase<>` which is not available in CoreWCF server-side projects.

---

### 2. eShopWinForms (net4.7 → net8.0-windows)

**Role:** Windows Forms desktop client consuming the WCF catalog service.

**Changes made:**

| Area | Before | After |
|---|---|---|
| Project file | Legacy MSBuild XML | SDK-style `Microsoft.NET.Sdk` |
| Target framework | `net47` | `net8.0-windows` |
| WCF client packages | Framework-shipped `System.ServiceModel` | `System.ServiceModel.Http 8.1.0` + `System.ServiceModel.Primitives 8.1.0` |
| WCF client construction | `new CatalogServiceClient()` (config-based) | `new CatalogServiceClient(binding, endpointAddress)` (explicit) |
| Service URL | `App.config` `<system.serviceModel>` | Environment variable `CatalogServiceUrl` with fallback to `http://localhost:62314/CatalogService.svc` |
| Nullable analysis | Not enabled | Enabled; events made nullable, null-conditional `?.Invoke` used |

**Files created/updated:**
- `eShopWinForms.csproj` — full SDK-style rewrite; UWP helper files excluded; `EnableWindowsTargeting=true` for Linux CI
- `Program.cs` — WCF client constructed with explicit `BasicHttpBinding` + `EndpointAddress`
- `Properties/AssemblyInfo.cs` — added `[assembly: SupportedOSPlatform("windows")]` (suppresses CA1416)
- `Controllers/ICatalogView.cs` — event declarations made nullable (`?`)
- `Views/CatalogView.cs` — event fields/declarations made nullable; `?.Invoke` for all event fires; null-guard on `SelectedItem`
- `Connected Services/eShopServiceReference/Reference.cs` — removed unsupported `ClientBase<T>(string)` constructors (not available in System.ServiceModel.Http 8.x)

**UWP helper files excluded** (not compiled): `Helpers/NotificationsHelper.cs`, `SettingsStorageExtensions.cs`, `UploadImageHelper.cs`, `DependencyObjectExtensions.cs`, `ResourceExtensions.cs`, `Json.cs` — these are UWP-specific files using `Windows.*` APIs that do not belong to a WinForms project and were not included in the original project's `<Compile>` items.

---

## Next Steps

1. **CoreWCF metadata endpoint**: The `UseRequestHeadersForMetadataAddressBehavior` service behavior added in `Program.cs` requires `CoreWCF.Http` — confirm it resolves at runtime on reverse-proxied environments.

2. **EF Core migrations**: The project uses `Database.EnsureCreated()` for development convenience. For production, generate proper EF Core migrations (`dotnet ef migrations add InitialCreate`) to manage schema changes incrementally.

3. **Database seeding idempotency**: `CatalogDBInitializer.Seed()` checks for any existing rows before inserting. If the database is partially seeded, some tables may get duplicates on re-run. Consider wrapping the seed in a transaction.

4. **WinForms cross-platform disclaimer**: `eShopWinForms` targets `net8.0-windows` and requires `EnableWindowsTargeting=true` to build on Linux CI. It can only run on Windows. This is expected for a WinForms app.

5. **UWP helper files**: Six UWP-specific helper files (`Helpers/*.cs`) remain on disk but are excluded from compilation. They can be safely deleted, or moved to a separate UWP project if that platform is still targeted.

6. **CoreWCF vulnerabilities**: Upgraded from CoreWCF 1.6.0 to 1.9.1 to resolve all NuGet security advisories. Monitor for future advisories.
