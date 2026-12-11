using Microsoft.FeatureManagement;
using ShopSwift.Contracts;
using ShopSwift.Web.Models;

namespace ShopSwift.Web.Services;

// Turns the cart into a PlaceOrderRequest for the Orders service, then empties the cart.
public class CheckoutService(ICartStore cart, OrdersClient orders, IFeatureManager features)
{
    public async Task<(OrderDto? Order, string? Error)> CheckoutAsync(string cartId, CheckoutRequest r, string? customerId)
    {
        var lines = await cart.GetLinesAsync(cartId);
        if (lines.Count == 0) return (null, "Your cart is empty.");

        var request = new PlaceOrderRequest(r.CustomerName, r.CustomerEmail, r.ShippingAddress, customerId,
            await features.IsEnabledAsync("FestiveSale"),
            lines.Select(l => new StockLine(l.Product.Id, l.Quantity)).ToList());

        var result = await orders.PlaceAsync(request);
        if (result.Order is not null) await cart.ClearAsync(cartId);
        return result;
    }
}
