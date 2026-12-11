using Microsoft.EntityFrameworkCore;
using ShopSwift.Web.Components;
using ShopSwift.Web.Data;
using ShopSwift.Web.Models;
using ShopSwift.Web.Services;

var builder = WebApplication.CreateBuilder(args);

// Episode 1: SQLite file. Episode 2 swaps this for Azure SQL Database with one line.
builder.Services.AddDbContext<ShopDb>(o =>
    o.UseSqlite(builder.Configuration.GetConnectionString("Shop") ?? "Data Source=shopswift.db"));

builder.Services.AddScoped<CartService>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<CartIdProvider>();

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddHealthChecks();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ShopDb>();
    db.Database.EnsureCreated();   // replaced by EF Core migrations in Episode 2
    SeedData.EnsureSeeded(db);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();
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

app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();
