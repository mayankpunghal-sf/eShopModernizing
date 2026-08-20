using CoreWCF;
using CoreWCF.Configuration;
using CoreWCF.Description;
using eShopWCFService;
using eShopWCFService.Data;
using eShopWCFService.Models.Infrastructure;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// ─── Provider resolution (R7: resolved once, fail-fast, immutable) ───────────
const string ProviderKey = "Data:Provider";
const string SqlServerConnKey = "AppDb_SqlServer";
const string PostgreSqlConnKey = "AppDb_PostgreSql";

var providerValue = builder.Configuration[ProviderKey];

if (string.IsNullOrWhiteSpace(providerValue))
    throw new InvalidOperationException(
        $"Configuration key '{ProviderKey}' is required. Allowed values: SqlServer | PostgreSql.");

if (!Enum.TryParse<DatabaseProvider>(providerValue, ignoreCase: false, out var provider))
    throw new InvalidOperationException(
        $"Configuration key '{ProviderKey}' has invalid value '{providerValue}'. Allowed values: SqlServer | PostgreSql.");

// Validate that the selected engine's connection string exists and is non-empty.
string selectedConnKey = provider == DatabaseProvider.SqlServer ? SqlServerConnKey : PostgreSqlConnKey;
var connectionString = builder.Configuration.GetConnectionString(selectedConnKey);

if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException(
        $"Connection string '{selectedConnKey}' is required for provider '{provider}' but is missing or empty.");

// Register the accessor as a singleton so any component can read the provider without sniffing.
builder.Services.AddSingleton<IDatabaseProviderAccessor>(new DatabaseProviderAccessor(provider));

// ─── EF Core — one DbContext, provider-conditional setup ─────────────────────
builder.Services.AddDbContext<EntityModel>(options =>
{
    if (provider == DatabaseProvider.SqlServer)
        options.UseSqlServer(connectionString);
    else
        options.UseNpgsql(connectionString);
});

// ─── CoreWCF services ─────────────────────────────────────────────────────────
builder.Services.AddTransient<CatalogService>();
builder.Services.AddServiceModelServices();
builder.Services.AddServiceModelMetadata();
builder.Services.AddSingleton<IServiceBehavior, UseRequestHeadersForMetadataAddressBehavior>();

var app = builder.Build();

// ─── Database initialisation ─────────────────────────────────────────────────
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<EntityModel>();
    db.Database.EnsureCreated();
    CatalogDBInitializer.Seed(db);
}

// ─── CoreWCF endpoint ─────────────────────────────────────────────────────────
app.UseServiceModel(serviceBuilder =>
{
    serviceBuilder.AddService<CatalogService>(serviceOptions =>
    {
        serviceOptions.DebugBehavior.IncludeExceptionDetailInFaults = true;
    });

    serviceBuilder.AddServiceEndpoint<CatalogService, ICatalogService>(
        new BasicHttpBinding(), "/CatalogService.svc");

    serviceBuilder.ConfigureServiceHostBase<CatalogService>(host =>
    {
        var metaBehavior = host.Description.Behaviors.Find<ServiceMetadataBehavior>();
        if (metaBehavior != null)
            metaBehavior.HttpGetEnabled = true;
    });
});

app.Run();
