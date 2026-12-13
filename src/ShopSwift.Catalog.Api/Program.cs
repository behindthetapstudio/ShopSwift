using Azure.Monitor.OpenTelemetry.AspNetCore;
using Microsoft.EntityFrameworkCore;
using ShopSwift.Contracts;

// Catalog service (Episode 8): owns products and stock. Its own database: PostgreSQL in Azure
// (Flexible Server, free 12 months on a free account), SQLite on your laptop.
var builder = WebApplication.CreateBuilder(args);

// Episode 16: one Application Insights resource sees every service. A request that goes
// Web → Orders → Catalog shows up as ONE end-to-end trace (distributed tracing with OpenTelemetry).
if (!string.IsNullOrEmpty(builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]))
    builder.Services.AddOpenTelemetry().UseAzureMonitor();

var cs = builder.Configuration.GetConnectionString("Catalog") ?? "Data Source=catalog.db";
if (cs.StartsWith("Host="))
{
    // Episode 17: in Azure there is no password. The managed identity gets a short-lived Entra token,
    // and Npgsql uses it as the password, refreshing it before it expires.
    var dsb = new Npgsql.NpgsqlDataSourceBuilder(cs);
    if (!cs.Contains("Password=", StringComparison.OrdinalIgnoreCase))
    {
        var credential = new Azure.Identity.DefaultAzureCredential();
        dsb.UsePeriodicPasswordProvider(async (_, ct) =>
            (await credential.GetTokenAsync(new Azure.Core.TokenRequestContext(["https://ossrdbms-aad.database.windows.net/.default"]), ct)).Token,
            TimeSpan.FromMinutes(50), TimeSpan.FromSeconds(5));
    }
    var dataSource = dsb.Build();
    builder.Services.AddDbContext<CatalogDb>(o => o.UseNpgsql(dataSource));
}
else
{
    builder.Services.AddDbContext<CatalogDb>(o => o.UseSqlite(cs));
}
builder.Services.AddHealthChecks();
builder.Services.AddSingleton<ProductSearch>();   // Episode 14

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
    db.Database.EnsureCreated();
    CatalogSeed.Ensure(db);
}

app.MapHealthChecks("/health");

var products = app.MapGroup("/products");

products.MapGet("/", async (CatalogDb db, string? category) =>
    await db.Products.AsNoTracking()
        .Where(p => category == null || p.Category == category)
        .OrderBy(p => p.Name)
        .Select(p => p.ToDto())
        .ToListAsync());

products.MapGet("/{id:int}", async (int id, CatalogDb db) =>
    await db.Products.FindAsync(id) is { } p ? Results.Ok(p.ToDto()) : Results.NotFound());

products.MapPut("/{id:int}/image", async (int id, ImageUpdate body, CatalogDb db) =>
{
    var p = await db.Products.FindAsync(id);
    if (p is null) return Results.NotFound();
    p.ImageUrl = body.ImageUrl;
    await db.SaveChangesAsync();
    return Results.NoContent();
});

// Reserve stock for an order: all lines or nothing, in one transaction.
// Returns the real prices so the Orders service never trusts prices from the browser.
products.MapPost("/reserve", async (List<StockLine> lines, CatalogDb db) =>
{
    await using var tx = await db.Database.BeginTransactionAsync();
    var reserved = new List<ReservedLine>();
    foreach (var line in lines)
    {
        var p = await db.Products.FindAsync(line.ProductId);
        if (p is null) return Results.NotFound($"Product {line.ProductId} not found.");
        if (line.Quantity < 1 || p.Stock < line.Quantity)
            return Results.Conflict($"Only {p.Stock} left of {p.Name}.");
        p.Stock -= line.Quantity;
        reserved.Add(new ReservedLine(p.Id, p.Name, p.Price, line.Quantity));
    }
    await db.SaveChangesAsync();
    await tx.CommitAsync();
    return Results.Ok(reserved);
});

// Episode 14: full-text search. Azure AI Search when configured, a simple LIKE query otherwise.
app.MapGet("/search", async (string q, ProductSearch search, CatalogDb db) => await search.SearchAsync(q, db));
app.MapPost("/search/reindex", async (ProductSearch search, CatalogDb db) =>
    Results.Ok(new { indexed = await search.ReindexAsync(db) }));

// Give stock back (used when an order is cancelled; Episode 12 makes this a saga step).
products.MapPost("/release", async (List<StockLine> lines, CatalogDb db) =>
{
    foreach (var line in lines)
        if (await db.Products.FindAsync(line.ProductId) is { } p) p.Stock += line.Quantity;
    await db.SaveChangesAsync();
    return Results.NoContent();
});

app.Run();

public record ImageUpdate(string ImageUrl);

public class Product
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Description { get; set; }
    public required string Category { get; set; }
    public decimal Price { get; set; }
    public int Stock { get; set; }
    public string ImageUrl { get; set; } = "/images/placeholder.svg";
    public ProductDto ToDto() => new(Id, Name, Description, Category, Price, Stock, ImageUrl);
}

public class CatalogDb(DbContextOptions<CatalogDb> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();
    protected override void OnModelCreating(ModelBuilder b) =>
        b.Entity<Product>(p =>
        {
            p.Property(x => x.Name).HasMaxLength(120);
            p.Property(x => x.Category).HasMaxLength(60);
            p.Property(x => x.Price).HasPrecision(10, 2);
            p.Property(x => x.Stock).IsConcurrencyToken();   // two buyers, one item: the second save fails safely
        });
}

public static class CatalogSeed
{
    public static void Ensure(CatalogDb db)
    {
        if (db.Products.Any()) return;
        (string n, string d, string c, decimal p, int s)[] items =
        [
            ("Filter Coffee Kit", "Steel filter, tumbler and davara. Brews two cups.", "Kitchen", 899m, 40),
            ("Masala Chai Blend", "250 g of strong CTC tea with cardamom and ginger.", "Kitchen", 249m, 120),
            ("Cotton Kurta", "Breathable cotton, relaxed fit. Indigo.", "Clothing", 1299m, 25),
            ("Running Shoes", "Light, cushioned, made for daily 5K runs.", "Footwear", 2999m, 18),
            ("Wireless Earbuds", "24-hour battery with the case. Fits small ears too.", "Electronics", 1999m, 30),
            ("Laptop Backpack", "Fits 15.6\" laptops. Rain cover included.", "Bags", 1599m, 22),
            ("Desk Lamp", "Warm LED with three brightness levels.", "Home", 749m, 35),
            ("Clean Code Notebook", "A5 dotted notebook for system design sketches.", "Stationery", 199m, 200)
        ];
        // Sample photos ship with the web app (wwwroot/images/products). Photos uploaded on the admin page replace them.
        db.Products.AddRange(items.Select(i => new Product { Name = i.n, Description = i.d, Category = i.c, Price = i.p, Stock = i.s,
                                                             ImageUrl = $"/images/products/{Slug(i.n)}.svg" }));
        db.SaveChanges();
    }

    static string Slug(string name) => name.ToLowerInvariant().Replace(' ', '-');
}
