using Microsoft.EntityFrameworkCore;
using ShopSwift.Web.Data;
using ShopSwift.Web.Models;

namespace ShopSwift.Web.Services;

// Placing an order touches three things at once: stock, the order, and the cart.
// In the monolith one database transaction keeps them consistent.
// In Episode 12 this becomes a saga across services, and you'll see why that's harder.
public class OrderService(ShopDb db, CartService cart, Microsoft.FeatureManagement.IFeatureManager features, ILogger<OrderService> logger)
{
    public async Task<Order> PlaceOrderAsync(string cartId, CheckoutRequest request, string? customerId = null)
    {
        if (string.IsNullOrWhiteSpace(request.CustomerName) || string.IsNullOrWhiteSpace(request.CustomerEmail)
            || string.IsNullOrWhiteSpace(request.ShippingAddress))
            throw new InvalidOperationException("Name, email and address are required.");

        var items = await cart.GetItemsAsync(cartId);
        if (items.Count == 0) throw new InvalidOperationException("Your cart is empty.");

        await using var tx = await db.Database.BeginTransactionAsync();

        var order = new Order
        {
            CustomerName = request.CustomerName.Trim(),
            CustomerEmail = request.CustomerEmail.Trim(),
            ShippingAddress = request.ShippingAddress.Trim(),
            CustomerId = customerId
        };

        // Feature flag from App Configuration (Episode 5): 10% off while the festive sale is on.
        var discount = await features.IsEnabledAsync("FestiveSale") ? 0.90m : 1.00m;

        foreach (var item in items)
        {
            var product = item.Product!;
            if (product.Stock < item.Quantity)
                throw new InvalidOperationException($"Only {product.Stock} left of {product.Name}.");

            product.Stock -= item.Quantity;
            order.Lines.Add(new OrderLine
            {
                ProductId = product.Id,
                ProductName = product.Name,
                UnitPrice = Math.Round(product.Price * discount, 2),
                Quantity = item.Quantity
            });
        }

        db.Orders.Add(order);
        db.CartItems.RemoveRange(items);
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        logger.LogInformation("Order {OrderId} placed: {Lines} lines, total {Total}", order.Id, order.Lines.Count, order.Total);
        return order;
    }

    public Task<List<Order>> ForCustomerAsync(string customerId) =>
        db.Orders.Include(o => o.Lines).AsNoTracking()
            .Where(o => o.CustomerId == customerId)
            .OrderByDescending(o => o.CreatedAtUtc)
            .ToListAsync();

    public Task<Order?> GetAsync(int id) =>
        db.Orders.Include(o => o.Lines).AsNoTracking().SingleOrDefaultAsync(o => o.Id == id);
}
