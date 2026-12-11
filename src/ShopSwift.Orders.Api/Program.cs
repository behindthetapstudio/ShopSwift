using Microsoft.EntityFrameworkCore;
using ShopSwift.Contracts;

// Orders service (Episode 8): owns orders. Its own database: the Azure SQL database from Episode 2.
// It talks to Catalog over HTTP to reserve stock, and never reads Catalog's tables.
var builder = WebApplication.CreateBuilder(args);

// Episode 16: one Application Insights resource sees every service. A request that goes
// Web → Orders → Catalog shows up as ONE end-to-end trace (distributed tracing with OpenTelemetry).
if (!string.IsNullOrEmpty(builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]))
    Azure.Monitor.OpenTelemetry.AspNetCore.OpenTelemetryBuilderExtensions.UseAzureMonitor(builder.Services.AddOpenTelemetry());

var cs = builder.Configuration.GetConnectionString("Orders") ?? "Data Source=orders.db";
builder.Services.AddDbContext<OrdersDb>(o =>
{
    if (cs.StartsWith("Server=")) o.UseSqlServer(cs, sql => sql.EnableRetryOnFailure()); else o.UseSqlite(cs);
});
builder.Services.AddHttpClient("catalog", c =>
    c.BaseAddress = new Uri(builder.Configuration["Services:Catalog"] ?? "http://localhost:5201"));
builder.Services.AddScoped<OrderPlacer>();

// Episode 10: after saving an order we publish an OrderPlaced message to a Service Bus queue.
// Whoever cares (emails, invoices, analytics) listens to the queue; Orders doesn't know or wait for them.
builder.Services.AddSingleton<IOrderEvents>(sp =>
{
    var cfg = builder.Configuration;
    if (cfg["ServiceBus:Namespace"] is { Length: > 0 } ns)          // Azure: managed identity
        return new ServiceBusOrderEvents(new Azure.Messaging.ServiceBus.ServiceBusClient(ns, new Azure.Identity.DefaultAzureCredential()));
    if (cfg["ServiceBus:ConnectionString"] is { Length: > 0 } conn)  // local Service Bus emulator
        return new ServiceBusOrderEvents(new Azure.Messaging.ServiceBus.ServiceBusClient(conn));
    return new LogOnlyOrderEvents(sp.GetRequiredService<ILogger<LogOnlyOrderEvents>>());
});
builder.Services.AddHealthChecks();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
    scope.ServiceProvider.GetRequiredService<OrdersDb>().Database.EnsureCreated();

app.MapHealthChecks("/health");

app.MapPost("/orders", async (PlaceOrderRequest request, OrderPlacer placer) =>
{
    var result = await placer.PlaceAsync(request);
    return result.Order is { } o ? Results.Created($"/orders/{o.Id}", o) : Results.Problem(result.Error, statusCode: 409);
});

app.MapGet("/orders/{id:int}", async (int id, OrdersDb db) =>
    await db.Orders.Include(o => o.Lines).AsNoTracking().SingleOrDefaultAsync(o => o.Id == id) is { } o
        ? Results.Ok(o.ToDto()) : Results.NotFound());

// Episode 12: the order saga moves an order to Paid or Cancelled.
app.MapPatch("/orders/{id:int}/status", async (int id, StatusUpdate body, OrdersDb db) =>
{
    string[] allowed = ["Paid", "Cancelled", "Shipped", "Refunded"];
    if (!allowed.Contains(body.Status)) return Results.BadRequest($"Unknown status {body.Status}.");
    var order = await db.Orders.FindAsync(id);
    if (order is null) return Results.NotFound();
    order.Status = body.Status;
    await db.SaveChangesAsync();
    return Results.NoContent();
});

app.MapGet("/customers/{customerId}/orders", async (string customerId, OrdersDb db) =>
    (await db.Orders.Include(o => o.Lines).AsNoTracking()
        .Where(o => o.CustomerId == customerId).OrderByDescending(o => o.CreatedAtUtc).ToListAsync())
    .Select(o => o.ToDto()));

app.Run();

public class OrderPlacer(OrdersDb db, IHttpClientFactory http, IOrderEvents events, ILogger<OrderPlacer> logger)
{
    public async Task<(OrderDto? Order, string? Error)> PlaceAsync(PlaceOrderRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.CustomerName) || string.IsNullOrWhiteSpace(r.CustomerEmail) || r.Lines.Count == 0)
            return (null, "Name, email and at least one item are required.");

        // 1. Ask Catalog to reserve stock and tell us the real prices.
        var res = await http.CreateClient("catalog").PostAsJsonAsync("/products/reserve", r.Lines);
        if (!res.IsSuccessStatusCode) return (null, await res.Content.ReadAsStringAsync());
        var reserved = (await res.Content.ReadFromJsonAsync<List<ReservedLine>>())!;

        // 2. Save the order in OUR database.
        var discount = r.FestiveSale ? 0.90m : 1.00m;
        var order = new Order
        {
            CustomerName = r.CustomerName.Trim(),
            CustomerEmail = r.CustomerEmail.Trim(),
            ShippingAddress = r.ShippingAddress.Trim(),
            CustomerId = r.CustomerId,
            Lines = reserved.Select(l => new OrderLine
            {
                ProductId = l.ProductId, ProductName = l.Name, UnitPrice = Math.Round(l.UnitPrice * discount, 2), Quantity = l.Quantity
            }).ToList()
        };
        db.Orders.Add(order);
        await db.SaveChangesAsync();
        // If this save had failed, the stock would stay reserved: two databases, no shared transaction.
        // Episode 12 fixes that properly with a saga.

        logger.LogInformation("Order {OrderId} placed, total {Total}", order.Id, order.Total);

        var dto = order.ToDto();
        await events.PublishAsync(new OrderPlaced(dto.Id, dto.CustomerName, dto.CustomerEmail, dto.Total, dto.CreatedAtUtc, dto.Lines));
        return (dto, null);
    }
}

public record StatusUpdate(string Status);

public interface IOrderEvents { Task PublishAsync(OrderPlaced e); }

public class ServiceBusOrderEvents(Azure.Messaging.ServiceBus.ServiceBusClient client) : IOrderEvents
{
    private readonly Azure.Messaging.ServiceBus.ServiceBusSender _sender = client.CreateSender("order-placed");

    public Task PublishAsync(OrderPlaced e) =>
        _sender.SendMessageAsync(new Azure.Messaging.ServiceBus.ServiceBusMessage(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(e))
        {
            MessageId = $"order-{e.OrderId}",          // stable id: traceable, and Standard-tier queues can drop duplicates by it
            ContentType = "application/json",
            Subject = nameof(OrderPlaced)
        });
}

public class LogOnlyOrderEvents(ILogger<LogOnlyOrderEvents> logger) : IOrderEvents
{
    public Task PublishAsync(OrderPlaced e)
    {
        logger.LogInformation("(no Service Bus configured) would publish OrderPlaced for order {OrderId}", e.OrderId);
        return Task.CompletedTask;
    }
}

public class Order
{
    public int Id { get; set; }
    public required string CustomerName { get; set; }
    public required string CustomerEmail { get; set; }
    public required string ShippingAddress { get; set; }
    public string? CustomerId { get; set; }
    public string Status { get; set; } = "Placed";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public List<OrderLine> Lines { get; set; } = [];
    public decimal Total => Lines.Sum(l => l.UnitPrice * l.Quantity);
    public OrderDto ToDto() => new(Id, CustomerName, CustomerEmail, Status, CreatedAtUtc, Total,
        Lines.Select(l => new OrderLineDto(l.ProductId, l.ProductName, l.UnitPrice, l.Quantity)).ToList());
}

public class OrderLine
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int ProductId { get; set; }
    public required string ProductName { get; set; }
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
}

public class OrdersDb(DbContextOptions<OrdersDb> options) : DbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();
    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Order>(o =>
        {
            o.Ignore(x => x.Total);
            o.Property(x => x.Status).HasMaxLength(20);
            o.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.OrderId);
        });
        b.Entity<OrderLine>(l => l.Property(x => x.UnitPrice).HasPrecision(10, 2));
    }
}
