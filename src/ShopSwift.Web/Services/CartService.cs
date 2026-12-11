using Microsoft.EntityFrameworkCore;
using ShopSwift.Web.Data;
using ShopSwift.Web.Models;

namespace ShopSwift.Web.Services;

// The cart stores product ids and quantities; names, prices and stock come live from the Catalog service.
public class CartService(ShopDb db, CatalogClient catalog) : ICartStore
{
    public async Task<List<CartLine>> GetLinesAsync(string cartId)
    {
        var items = await db.CartItems.AsNoTracking().Where(c => c.CartId == cartId).OrderBy(c => c.Id).ToListAsync();
        var lines = new List<CartLine>();
        foreach (var i in items)
            if (await catalog.GetProductAsync(i.ProductId) is { } p) lines.Add(new CartLine(p, i.Quantity));
        return lines;
    }

    public async Task AddAsync(string cartId, int productId, int quantity = 1)
    {
        var product = await catalog.GetProductAsync(productId) ?? throw new InvalidOperationException("Product not found.");
        var line = await db.CartItems.SingleOrDefaultAsync(c => c.CartId == cartId && c.ProductId == productId);
        var newQuantity = (line?.Quantity ?? 0) + quantity;
        if (newQuantity > product.Stock) throw new InvalidOperationException($"Only {product.Stock} left of {product.Name}.");
        if (line is null) db.CartItems.Add(new CartItem { CartId = cartId, ProductId = productId, Quantity = quantity });
        else line.Quantity = newQuantity;
        await db.SaveChangesAsync();
    }

    public async Task SetQuantityAsync(string cartId, int productId, int quantity)
    {
        var line = await db.CartItems.SingleOrDefaultAsync(c => c.CartId == cartId && c.ProductId == productId);
        if (line is null) return;
        if (quantity <= 0) db.CartItems.Remove(line); else line.Quantity = quantity;
        await db.SaveChangesAsync();
    }

    public Task ClearAsync(string cartId) => db.CartItems.Where(c => c.CartId == cartId).ExecuteDeleteAsync();
}

// Everything the pages need from a cart. Episode 9 adds a Cosmos DB implementation behind the same interface.
public interface ICartStore
{
    Task<List<CartLine>> GetLinesAsync(string cartId);
    Task AddAsync(string cartId, int productId, int quantity = 1);
    Task SetQuantityAsync(string cartId, int productId, int quantity);
    Task ClearAsync(string cartId);
}
