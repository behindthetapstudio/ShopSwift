namespace ShopSwift.Web.Models;

// A product in the catalog. Price is in rupees, stored as decimal (never use double for money).
public class Product
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Description { get; set; }
    public required string Category { get; set; }
    public decimal Price { get; set; }
    public int Stock { get; set; }
    public string ImageUrl { get; set; } = "/images/placeholder.svg";
}

// One line in a shopper's cart. CartId identifies the browser (no sign-in yet; that comes in Episode 6).
public class CartItem
{
    public int Id { get; set; }
    public required string CartId { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int Quantity { get; set; }
}

public enum OrderStatus { Placed, Paid, Shipped, Cancelled, Refunded }

public class Order
{
    public int Id { get; set; }
    public required string CustomerName { get; set; }
    public required string CustomerEmail { get; set; }
    public string? CustomerId { get; set; }          // Entra External ID object id when signed in (Episode 6)
    public required string ShippingAddress { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.Placed;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public List<OrderLine> Lines { get; set; } = [];
    public decimal Total => Lines.Sum(l => l.UnitPrice * l.Quantity);
}

// Order lines copy the name and price at the moment of purchase:
// if the product price changes tomorrow, old orders must not change.
public class OrderLine
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int ProductId { get; set; }
    public required string ProductName { get; set; }
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
}

public record CheckoutRequest(string CustomerName, string CustomerEmail, string ShippingAddress);
