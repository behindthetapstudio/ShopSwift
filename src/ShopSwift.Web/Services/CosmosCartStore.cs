using System.Net;
using Microsoft.Azure.Cosmos;
using ShopSwift.Web.Models;

namespace ShopSwift.Web.Services;

// Episode 9: one Cosmos DB document per cart.
//   { "id": "<cartId>", "items": [ { "productId": 3, "quantity": 2 } ], "ttl": 2592000 }
// Partition key = /id, so every read and write touches exactly one small document: the cheapest pattern in Cosmos.
// ttl: Cosmos deletes abandoned carts by itself after 30 days.
public class CosmosCartStore(CosmosClient cosmos, CatalogClient catalog, IConfiguration config) : ICartStore
{
    private Container Carts => cosmos.GetContainer(config["Cosmos:Database"] ?? "shopswift", "carts");

    public async Task<List<CartLine>> GetLinesAsync(string cartId)
    {
        var doc = await LoadAsync(cartId);
        var lines = new List<CartLine>();
        foreach (var i in doc.Items)
            if (await catalog.GetProductAsync(i.ProductId) is { } p) lines.Add(new CartLine(p, i.Quantity));
        return lines;
    }

    public async Task AddAsync(string cartId, int productId, int quantity = 1)
    {
        var product = await catalog.GetProductAsync(productId) ?? throw new InvalidOperationException("Product not found.");
        var doc = await LoadAsync(cartId);
        var item = doc.Items.FirstOrDefault(i => i.ProductId == productId);
        var newQuantity = (item?.Quantity ?? 0) + quantity;
        if (newQuantity > product.Stock) throw new InvalidOperationException($"Only {product.Stock} left of {product.Name}.");
        if (item is null) doc.Items.Add(new CartDocItem(productId, quantity));
        else doc.Items[doc.Items.IndexOf(item)] = item with { Quantity = newQuantity };
        await Carts.UpsertItemAsync(doc, new PartitionKey(cartId));
    }

    public async Task SetQuantityAsync(string cartId, int productId, int quantity)
    {
        var doc = await LoadAsync(cartId);
        doc.Items.RemoveAll(i => i.ProductId == productId);
        if (quantity > 0) doc.Items.Add(new CartDocItem(productId, quantity));
        await Carts.UpsertItemAsync(doc, new PartitionKey(cartId));
    }

    public async Task ClearAsync(string cartId)
    {
        try { await Carts.DeleteItemAsync<CartDoc>(cartId, new PartitionKey(cartId)); }
        catch (CosmosException e) when (e.StatusCode == HttpStatusCode.NotFound) { }
    }

    private async Task<CartDoc> LoadAsync(string cartId)
    {
        try { return (await Carts.ReadItemAsync<CartDoc>(cartId, new PartitionKey(cartId))).Resource; }   // a "point read": 1 RU
        catch (CosmosException e) when (e.StatusCode == HttpStatusCode.NotFound) { return new CartDoc(cartId, []); }
    }
}

public record CartDoc(string Id, List<CartDocItem> Items, int Ttl = 60 * 60 * 24 * 30);
public record CartDocItem(int ProductId, int Quantity);
