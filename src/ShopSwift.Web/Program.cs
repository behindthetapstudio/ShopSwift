using Microsoft.EntityFrameworkCore;
using ShopSwift.Web.Components;
using ShopSwift.Web.Data;
using ShopSwift.Web.Models;
using ShopSwift.Web.Services;
using Microsoft.FeatureManagement;

var builder = WebApplication.CreateBuilder(args);

// Episode 5: settings and feature flags from Azure App Configuration (free tier). Flags refresh every 30 s,
// so we can switch the festive sale on and off without redeploying. Without App Configuration
// the flags come from appsettings.json ("feature_management" section).
if (builder.Configuration["AppConfig:Endpoint"] is { Length: > 0 } appConfigEndpoint)
{
    builder.Configuration.AddAzureAppConfiguration(o => o
        .Connect(new Uri(appConfigEndpoint), new Azure.Identity.DefaultAzureCredential())
        .Select("ShopSwift:*")
        .UseFeatureFlags(f => f.SetRefreshInterval(TimeSpan.FromSeconds(30))));
    builder.Services.AddAzureAppConfiguration();
}
builder.Services.AddFeatureManagement();

// Episode 4: secrets come from Key Vault. Every secret in the vault becomes a configuration value
// ("Payments--ApiKey" in the vault = "Payments:ApiKey" in code). The app reads them with its managed identity,
// so the only thing in app settings is the vault's address, which isn't secret.
if (builder.Configuration["KeyVault:Uri"] is { Length: > 0 } vaultUri)
{
    builder.Configuration.AddAzureKeyVault(new Uri(vaultUri), new Azure.Identity.DefaultAzureCredential());
}

// Episode 1 used a SQLite file. Episode 2 adds Azure SQL Database: same code, different provider,
// chosen by configuration. Locally you keep SQLite; in Azure the app setting Database__Provider = SqlServer.
// A DbContextFactory lets pages create a short-lived DbContext per query. Blazor Server keeps one scope per
// browser tab for a long time, so a single shared DbContext there can be hit by two operations at once.
// (AddDbContextFactory also registers ShopDb itself as scoped, which the cart and order services use.)
var provider = builder.Configuration["Database:Provider"] ?? "Sqlite";
var shopConnection = builder.Configuration.GetConnectionString("Shop") ?? "Data Source=shopswift.db";
builder.Services.AddDbContextFactory<ShopDb>(o =>
{
    if (provider == "SqlServer")
        // Passwordless: "Authentication=Active Directory Default" signs in with the app's managed identity
        // in Azure, and with your own az login on your laptop. No password in any file.
        o.UseSqlServer(shopConnection, sql => sql.EnableRetryOnFailure());
    else
        o.UseSqlite(shopConnection);
});

// Episode 3: product images live in Blob Storage. Locally: Azurite (the storage emulator) with its well-known
// development connection string. In Azure: the account URL + the app's managed identity, no keys.
builder.Services.AddSingleton(sp =>
{
    var cfg = builder.Configuration;
    var url = cfg["Storage:BlobUrl"];
    return url is { Length: > 0 }
        ? new Azure.Storage.Blobs.BlobServiceClient(new Uri(url), new Azure.Identity.DefaultAzureCredential())
        : new Azure.Storage.Blobs.BlobServiceClient(cfg["Storage:ConnectionString"] ?? "UseDevelopmentStorage=true");
});
builder.Services.AddSingleton<ImageService>();
builder.Services.AddScoped<CartService>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<CartIdProvider>();

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddHealthChecks();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ShopDb>();
    db.Database.EnsureCreated();   // creates the tables on first run (SQLite file or Azure SQL database)
    SeedData.EnsureSeeded(db);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();
if (builder.Configuration["AppConfig:Endpoint"] is { Length: > 0 }) app.UseAzureAppConfiguration();
app.UseAntiforgery();
app.MapStaticAssets();

// A tiny public API. Later the Catalog service takes it over (Episode 8).
var api = app.MapGroup("/api");
api.MapGet("/products", async (ShopDb db, string? category) =>
    await db.Products.AsNoTracking()
        .Where(p => category == null || p.Category == category)
        .OrderBy(p => p.Name)
        .ToListAsync());
api.MapGet("/products/{id:int}", async (int id, ShopDb db) =>
    await db.Products.FindAsync(id) is { } p ? Results.Ok(p) : Results.NotFound());

app.MapHealthChecks("/health");
app.MapGet("/api/info", (IConfiguration c, IWebHostEnvironment env) => new
{
    // Never print a secret. We only say WHETHER the payment key arrived from Key Vault.
    paymentKeyLoaded = !string.IsNullOrEmpty(c["Payments:ApiKey"]),
    app = "ShopSwift.Web",
    environment = env.EnvironmentName,
    database = provider,
    slot = c["WEBSITE_SLOT_NAME"] ?? "local",
    server = Environment.MachineName
});

app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();
