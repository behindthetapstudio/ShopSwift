namespace ShopSwift.Web.Models;

// Since Episode 8 the web app no longer owns products or orders: those live in the Catalog and Orders services.
// It only keeps the cart (until Episode 9 moves it to Cosmos DB).
public class CartItem
{
    public int Id { get; set; }
    public required string CartId { get; set; }
    public int ProductId { get; set; }
    public int Quantity { get; set; }
}

public record CartLine(ShopSwift.Contracts.ProductDto Product, int Quantity)
{
    public decimal Subtotal => Product.Price * Quantity;
}

public record CheckoutRequest(string CustomerName, string CustomerEmail, string ShippingAddress);
