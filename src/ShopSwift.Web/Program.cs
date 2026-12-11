using Microsoft.EntityFrameworkCore;
using ShopSwift.Web.Components;
using ShopSwift.Web.Data;
using ShopSwift.Web.Models;
using ShopSwift.Web.Services;
using Microsoft.FeatureManagement;
using Microsoft.Identity.Web;
using Microsoft.Identity.Web.UI;

var builder = WebApplication.CreateBuilder(args);

// Episode 16: one Application Insights resource sees every service. A request that goes
// Web → Orders → Catalog shows up as ONE end-to-end trace (distributed tracing with OpenTelemetry).
if (!string.IsNullOrEmpty(builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]))
    Azure.Monitor.OpenTelemetry.AspNetCore.OpenTelemetryBuilderExtensions.UseAzureMonitor(builder.Services.AddOpenTelemetry());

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
// Episode 8: products and orders now live in their own services.
builder.Services.AddHttpClient<CatalogClient>(c => c.BaseAddress = new Uri(builder.Configuration["Services:Catalog"] ?? "http://localhost:5201"));
builder.Services.AddHttpClient<OrdersClient>(c => c.BaseAddress = new Uri(builder.Configuration["Services:Orders"] ?? "http://localhost:5202"));
// Episode 9: the cart moves to Cosmos DB when Cosmos:Endpoint is set; otherwise it stays in the local database.
if (builder.Configuration["Cosmos:Endpoint"] is { Length: > 0 } cosmosEndpoint)
{
    builder.Services.AddSingleton(_ => new Microsoft.Azure.Cosmos.CosmosClient(cosmosEndpoint, new Azure.Identity.DefaultAzureCredential(),
        new Microsoft.Azure.Cosmos.CosmosClientOptions { UseSystemTextJsonSerializerWithOptions = new(System.Text.Json.JsonSerializerDefaults.Web) }));
    builder.Services.AddScoped<ICartStore, CosmosCartStore>();
}
else
{
    builder.Services.AddScoped<ICartStore, CartService>();
}
builder.Services.AddScoped<CheckoutService>();
builder.Services.AddScoped<CartIdProvider>();

// Episode 6: customer sign-in with Microsoft Entra External ID (free for the first 50,000 monthly users).
// Customers sign up with email + one-time code; we never store a password.
var authEnabled = builder.Configuration["AzureAd:ClientId"] is { Length: > 0 };
if (authEnabled)
{
    builder.Services.AddAuthentication(Microsoft.AspNetCore.Authentication.OpenIdConnect.OpenIdConnectDefaults.AuthenticationScheme)
        .AddMicrosoftIdentityWebApp(builder.Configuration.GetSection("AzureAd"));
    builder.Services.AddControllersWithViews().AddMicrosoftIdentityUI();
}
else
{
    // Sign-in not configured yet (Episodes 1-5, or running locally): a plain cookie scheme keeps
    // [Authorize] pages working; they simply show "please sign in".
    builder.Services.AddAuthentication(Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme)
        .AddCookie(o => o.LoginPath = "/");
}
builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddHealthChecks();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ShopDb>();
    db.Database.EnsureCreated();   // the web app's own database now holds only carts
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();
if (builder.Configuration["AppConfig:Endpoint"] is { Length: > 0 }) app.UseAzureAppConfiguration();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
if (authEnabled) app.MapControllers();   // /MicrosoftIdentity/Account/SignIn and SignOut
app.MapStaticAssets();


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
