namespace ShopSwift.Contracts;

// Shapes that travel between services. Services share these records, never their database tables.

public record ProductDto(int Id, string Name, string Description, string Category, decimal Price, int Stock, string ImageUrl);

public record StockLine(int ProductId, int Quantity);

// Catalog answers a reservation with the price it charged, so Orders never trusts a price sent by the browser.
public record ReservedLine(int ProductId, string Name, decimal UnitPrice, int Quantity);

public record PlaceOrderRequest(string CustomerName, string CustomerEmail, string ShippingAddress, string? CustomerId,
                                bool FestiveSale, List<StockLine> Lines);

public record OrderLineDto(int ProductId, string ProductName, decimal UnitPrice, int Quantity);

public record OrderDto(int Id, string CustomerName, string CustomerEmail, string Status, DateTime CreatedAtUtc,
                       decimal Total, List<OrderLineDto> Lines);

// Published to Service Bus when an order is placed (Episode 10).
public record OrderPlaced(int OrderId, string CustomerName, string CustomerEmail, decimal Total, DateTime PlacedAtUtc,
                          List<OrderLineDto> Lines);
