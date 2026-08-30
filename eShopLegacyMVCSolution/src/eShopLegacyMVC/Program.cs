using Autofac;
using Autofac.Extensions.DependencyInjection;
using eShopLegacyMVC.Data;
using eShopLegacyMVC.Models;
using eShopLegacyMVC.Models.Infrastructure;
using eShopLegacyMVC.Modules;
using log4net;
using log4net.Config;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using System;
using System.IO;
using System.Reflection;

[assembly: log4net.Config.XmlConfigurator(ConfigFile = "log4Net.xml")]

var builder = WebApplication.CreateBuilder(args);

// ── Configure log4net ──────────────────────────────────────────────────────────
var logRepository = LogManager.GetRepository(Assembly.GetEntryAssembly());
XmlConfigurator.Configure(logRepository, new FileInfo(Path.Combine(builder.Environment.ContentRootPath, "log4Net.xml")));

// ── Resolve database provider (single source of truth, fails fast on bad config) ──
// R7: provider is determined exactly once here and never re-sniffed elsewhere.
var providerAccessor = new DatabaseProviderAccessor(builder.Configuration);

// Startup validation: the connection string for the selected provider must be present.
var activeConnectionString = builder.Configuration.GetConnectionString(providerAccessor.Provider.ToString());
if (string.IsNullOrWhiteSpace(activeConnectionString))
    throw new InvalidOperationException(
        $"Connection string '{providerAccessor.Provider}' is required when DatabaseProvider is set to " +
        $"'{providerAccessor.Provider}' but it is missing or empty in ConnectionStrings configuration.");

// ── Use Autofac as the DI container ───────────────────────────────────────────
builder.Host.UseServiceProviderFactory(new AutofacServiceProviderFactory());

// ── Register framework services ───────────────────────────────────────────────
builder.Services.AddControllersWithViews();
builder.Services.AddSession();
builder.Services.AddHttpContextAccessor();

// ── Register provider abstractions as singletons ──────────────────────────────
builder.Services.AddSingleton<IDatabaseProviderAccessor>(providerAccessor);

builder.Services.AddSingleton<ISqlDialect>(
    providerAccessor.Provider == DatabaseProvider.SqlServer
        ? (ISqlDialect)new SqlServerDialect()
        : new PostgreSqlDialect());

builder.Services.AddSingleton<IDbConnectionFactory, DbConnectionFactory>();

// ── Register EF Core DbContext with the correct provider ──────────────────────
bool useMockData = builder.Configuration.GetValue<bool>("UseMockData");
if (!useMockData)
{
    builder.Services.AddDbContext<CatalogDBContext>(options =>
    {
        if (providerAccessor.Provider == DatabaseProvider.SqlServer)
            options.UseSqlServer(activeConnectionString);
        else
            options.UseNpgsql(activeConnectionString);
    });
}

// ── Register application modules ──────────────────────────────────────────────
builder.Host.ConfigureContainer<ContainerBuilder>(containerBuilder =>
{
    containerBuilder.RegisterModule(new ApplicationModule(useMockData));
});

var app = builder.Build();

// ── Initialize DB ──────────────────────────────────────────────────────────────
if (!useMockData)
{
    using var scope = app.Services.CreateScope();
    var dbInitializer = scope.ServiceProvider.GetRequiredService<CatalogDBInitializer>();
    var db = scope.ServiceProvider.GetRequiredService<CatalogDBContext>();
    dbInitializer.Initialize(db);
}

// ── HTTP pipeline ──────────────────────────────────────────────────────────────
if (app.Environment.IsDevelopment())
    app.UseDeveloperExceptionPage();
else
    app.UseExceptionHandler("/Catalog/Error");

// Serve static files from wwwroot and only the specific content-root folders that need
// to be web-accessible (Content, Scripts, Images, fonts, Pics). Serving the entire
// content root would also expose Setup/, seed files, config and source files.
app.UseStaticFiles();
foreach (var staticFolder in new[] { "Content", "Scripts", "Images", "fonts", "Pics" })
{
    var folderPath = Path.Combine(app.Environment.ContentRootPath, staticFolder);
    if (Directory.Exists(folderPath))
    {
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(folderPath),
            RequestPath = "/" + staticFolder
        });
    }
}

app.UseSession();
app.UseRouting();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Catalog}/{action=Index}/{id?}");

app.MapControllers();

app.Run();
