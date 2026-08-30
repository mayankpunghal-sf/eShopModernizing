# Migration Summary: eShopLegacyMVC → .NET 8

## Status: ✅ BUILD SUCCEEDED — 0 Errors, 0 Warnings

```
Build succeeded.
    0 Warning(s)
    0 Error(s)
```

---

## Projects Migrated

| Project | From | To |
|---------|------|----|
| `eShopLegacyMVC` | .NET Framework 4.7.2 (old-style csproj) | net8.0 (SDK-style) |
| `eShopLegacy.Utilities` | netstandard2.0 | net8.0 |
| `eShopPorted` | net8.0 (had legacy packages/patterns) | net8.0 (cleaned up) |

---

## Changes Made

### eShopLegacyMVC (src/eShopLegacyMVC/)

**Project File (`eShopLegacyMVC.csproj`)**
- Replaced old-style `.csproj` with SDK-style `<Project Sdk="Microsoft.NET.Sdk.Web">`
- Targeting `net8.0`
- Removed all Framework-specific packages: `System.Web.Mvc`, `System.Web.Http`, `EntityFramework 6`, `Autofac.Mvc5`, `Autofac.WebApi2`, `Microsoft.AspNet.*`, `WebGrease`, `Antlr`, `ApplicationInsights`, `Microsoft.CodeDom.Providers.*`, `Microsoft.Net.Compilers`, `Microsoft.Web.Infrastructure`
- Added ASP.NET Core 8 packages: `Autofac 8.0.0`, `Autofac.Extensions.DependencyInjection 9.0.0`, `Microsoft.EntityFrameworkCore.SqlServer 8.0.0`, `log4net 3.3.2`, `Newtonsoft.Json 13.0.3`
- Added `<GenerateAssemblyInfo>false</GenerateAssemblyInfo>` to prevent conflict with existing `AssemblyInfo.cs`

**Application Entry Point**
- Created `Program.cs` (replaces `Global.asax.cs`)
  - Minimal hosting model with `WebApplication.CreateBuilder`
  - Autofac DI via `UseServiceProviderFactory(new AutofacServiceProviderFactory())`
  - `AddControllersWithViews()`, `AddSession()`, `AddHttpContextAccessor()`
  - EF Core `AddDbContext<CatalogDBContext>` (conditional on `UseMockData`)
  - DB initialization on startup via `CatalogDBInitializer.Initialize()`
  - `UseStaticFiles()` with `PhysicalFileProvider` for content root (serves Content, Scripts, Images, Pics, fonts)
  - `UseSession()`, `UseRouting()`, attribute routing + default MVC route
- Created `appsettings.json` (replaces `Web.config`)
  - ConnectionString for `CatalogDBContext`
  - `UseMockData`, `UseCustomizationData` settings

**App_Start Files** — Converted to empty stubs (logic moved to Program.cs):
- `BundleConfig.cs` — Bundling not needed; static files served directly
- `RouteConfig.cs` — Routes in Program.cs
- `FilterConfig.cs` — Filters in Program.cs via AddControllersWithViews
- `WebApiConfig.cs` — API routing via MapControllers()

**Global.asax.cs** — Replaced with empty stub; all logic is in Program.cs

**Models**
- `CatalogDBContext.cs` — EF6 → EF Core: `DbContext(DbContextOptions<T>)` constructor, `ModelBuilder` instead of `DbModelBuilder`, updated fluent API for EF Core conventions
- `CatalogItemHiLoGenerator.cs` — `db.Database.SqlQuery<Int64>` → `db.Database.SqlQueryRaw<long>().ToList()`
- `CatalogBrand.cs`, `CatalogType.cs` — Removed `using System.Web`
- `Models/Infrastructure/PreconfiguredData.cs` — Removed `using System.Web`, `using System.Linq`, `using System.Web.Http`
- `Models/Infrastructure/CatalogDBInitializer.cs` — EF6 `CreateDatabaseIfNotExists<T>` → custom `Initialize(context)` method using `EnsureCreated()` and seeding logic; replaced `HostingEnvironment.ApplicationPhysicalPath` with `IWebHostEnvironment.ContentRootPath`; replaced `Database.ExecuteSqlCommand` with `ExecuteSqlRaw`; replaced `context.Database.SqlQuery` with `SqlQueryRaw`

**Services**
- `CatalogService.cs` — `using System.Data.Entity` → `using Microsoft.EntityFrameworkCore`; added `.ToList()` on `GetCatalogTypes()` and `GetCatalogBrands()` to avoid lazy-loaded IQueryable issues
- `CatalogServiceMock.cs` — Removed `using System.Web`

**Controllers**
- `Controllers/CatalogController.cs` — `using System.Web.Mvc` → `using Microsoft.AspNetCore.Mvc`; `ActionResult` → `IActionResult`; `HttpStatusCodeResult(HttpStatusCode.BadRequest)` → `BadRequest()`; `HttpNotFound()` → `NotFound()`; `SelectList` fully qualified; `this.Request.Url.Scheme` → `Request.Scheme`
- `Controllers/PicController.cs` — Replaced `Server.MapPath("~/Pics")` with `IWebHostEnvironment.ContentRootPath`; updated return types and error results
- `Controllers/Api/CatalogController.cs` — Removed `System.Web.Mvc` dependency, converted to ASP.NET Core MVC
- `Controllers/WebApi/BrandsController.cs` — `ApiController` → `ControllerBase` with `[ApiController]`; `IHttpActionResult` → `IActionResult`; `System.Web.Http` → `Microsoft.AspNetCore.Mvc`; removed `System.Runtime.Remoting.Messaging` (not in .NET 8)
- `Controllers/WebApi/FilesController.cs` — Same WebAPI migration; removed `[Serializable]` attribute on DTO

**Modules**
- `Modules/ApplicationModule.cs` — Removed `RegisterControllers`/`RegisterApiControllers` (not needed in .NET 8 DI), removed `DependencyResolver.SetResolver` (replaced by Autofac factory pattern)

**Views**
- `Views/_ViewImports.cshtml` — Created new file with `@using` directives and `@addTagHelper *, Microsoft.AspNetCore.Mvc.TagHelpers`
- `Views/Shared/_Layout.cshtml` — Replaced `@Styles.Render("~/Content/css")` with `<link>` tags; replaced `@Scripts.Render(...)` with `<script>` tags; replaced `HttpContext.Current.Session[...]` with `Context.Session.GetString(...)` (requires `using Microsoft.AspNetCore.Http` via `_ViewImports`)
- `Views/Catalog/Index.cshtml` — Replaced `@Html.Partial(...)` with `@await Html.PartialAsync(...)` (resolves MVC1000 deadlock warning)
- `Views/Catalog/Create.cshtml` — Replaced `@Scripts.Render("~/bundles/jqueryval")` with direct script tags
- `Views/Catalog/Edit.cshtml` — Same as Create

**Properties/AssemblyInfo.cs** — Removed `[assembly: log4net.Config.XmlConfigurator(...)]` (moved to Program.cs as an assembly-level attribute)

### eShopLegacy.Utilities

- `eShopLegacy.Utilities.csproj` — Changed target from `netstandard2.0` to `net8.0`; added `<GenerateAssemblyInfo>false</GenerateAssemblyInfo>`; removed old package references
- `Serializing.cs` — Replaced `BinaryFormatter` (removed in .NET 8) with `System.Text.Json.JsonSerializer`. `SerializeBinary` now JSON-serializes to a stream; `DeserializeBinary` reads the JSON string back.

### eShopPorted

- `eShopPorted.csproj` — Removed .NET Framework-only packages (`Autofac.Mvc5`, `WebGrease`, `Antlr4`, `Microsoft.CSharp`); upgraded `Autofac` from 4.9.1 to 8.0.0; upgraded `Autofac.Extensions.DependencyInjection` from 4.4.0 to 9.0.0; upgraded `log4net` to 3.3.2
- `Startup.cs` — Migrated from old `IServiceProvider ConfigureServices()` + `builder.Populate()` Autofac pattern to `ConfigureServices()` + `ConfigureContainer(ContainerBuilder)` pattern; replaced `IHostingEnvironment` with `IWebHostEnvironment`; replaced `app.UseMvc()` with `app.UseRouting()` + `app.UseEndpoints()`
- `Program.cs` — Migrated from `WebHost.CreateDefaultBuilder` to `Host.CreateDefaultBuilder().UseServiceProviderFactory(new AutofacServiceProviderFactory())`
- `Controllers/PicController.cs` — Replaced `System.Web.Mvc` with `Microsoft.AspNetCore.Mvc`; replaced `HttpStatusCodeResult` with `BadRequest()`/`NotFound()`; added `IWebHostEnvironment` injection; removed `Server.MapPath`
- `Views/Catalog/Index.cshtml` — Replaced `@Html.Partial()` with `@await Html.PartialAsync()` (resolves MVC1000)

---

## Next Steps

1. **BinaryFormatter replacement behavioral note**: `Serializing.SerializeBinary` now uses JSON instead of binary format. If any existing binary-serialized data is stored/transmitted and needs to be deserialized with the old `DeserializeBinary`, those consumers must be updated. The `[Serializable]` attribute on `BrandDTO` in `FilesController` was removed as it's no longer needed.

2. **Static file serving**: The app serves static files from `ContentRootPath` (the project directory). For production/Docker deployments, consider moving `Content/`, `Scripts/`, `Images/`, `Pics/`, and `fonts/` directories to a `wwwroot/` folder and updating views accordingly. The eShopPorted project already uses `wwwroot/`.

3. **log4net configuration**: The `log4Net.xml` file is copied to the output directory. In .NET 8, the assembly-level `[XmlConfigurator]` attribute is also applied at application startup in `Program.cs`. The `LogicalThreadContext` usage (originally in `Global.asax.cs` `Application_BeginRequest`) was removed when the file was converted to a stub — if request-scoped logging context is needed, implement it as ASP.NET Core middleware.

4. **Session initialization**: Session values (`MachineName`, `SessionStartTime`) were previously set in `Session_Start` in `Global.asax.cs`. This event has no equivalent in ASP.NET Core. These values are read in `_Layout.cshtml` — if needed, initialize them via a middleware or the session middleware's default empty-session behavior.

5. **EF Core migrations**: No EF Core migrations exist for `eShopLegacyMVC`. The `CatalogDBInitializer` uses `EnsureCreated()` + seeding. For production, proper EF Core migrations should be generated with `dotnet ef migrations add Initial`.

6. **`eShopPorted` Views**: The `eShopPorted/Views/Web.config` is still present but not used by ASP.NET Core Razor. It can be removed. The `eShopPorted` project also retains a `Views/Web.config` that may be excluded from the build.
