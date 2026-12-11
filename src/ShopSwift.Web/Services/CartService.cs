using Microsoft.EntityFrameworkCore;
using ShopSwift.Web.Data;
using ShopSwift.Web.Models;

namespace ShopSwift.Web.Services;

// Cart logic lives in a service, not in the pages, so the same rules serve the Blazor UI and the API.
// In Episode 9 this class gets a Cosmos DB twin and the pages won't notice.
public class CartService(ShopDb db)
{
    public Task<List<CartItem>> GetItemsAsync(string cartId) =>
        db.CartItems.Include(c => c.Product)
            .Where(c => c.CartId == cartId)
            .OrderBy(c => c.Id)
            .ToListAsync();

    public async Task<int> CountAsync(string cartId) =>
        await db.CartItems.Where(c => c.CartId == cartId).SumAsync(c => (int?)c.Quantity) ?? 0;

    public async Task AddAsync(string cartId, int productId, int quantity = 1)
    {
        if (quantity < 1) throw new ArgumentOutOfRangeException(nameof(quantity));

        var product = await db.Products.FindAsync(productId)
            ?? throw new InvalidOperationException($"Product {productId} not found.");

        var line = await db.CartItems.SingleOrDefaultAsync(c => c.CartId == cartId && c.ProductId == productId);
        var newQuantity = (line?.Quantity ?? 0) + quantity;
        if (newQuantity > product.Stock)
            throw new InvalidOperationException($"Only {product.Stock} left of {product.Name}.");

        if (line is null)
            db.CartItems.Add(new CartItem { CartId = cartId, ProductId = productId, Quantity = quantity });
        else
            line.Quantity = newQuantity;

        await db.SaveChangesAsync();
    }

    public async Task SetQuantityAsync(string cartId, int productId, int quantity)
    {
        var line = await db.CartItems.SingleOrDefaultAsync(c => c.CartId == cartId && c.ProductId == productId);
        if (line is null) return;
        if (quantity <= 0) db.CartItems.Remove(line);
        else line.Quantity = quantity;
        await db.SaveChangesAsync();
    }

    public Task ClearAsync(string cartId) =>
        db.CartItems.Where(c => c.CartId == cartId).ExecuteDeleteAsync();
}
