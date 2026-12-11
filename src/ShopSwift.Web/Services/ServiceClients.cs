using System.Net;
using ShopSwift.Contracts;

namespace ShopSwift.Web.Services;

// Typed HTTP clients for the services the web app calls. Base addresses come from configuration
// (Services:Catalog, Services:Orders), so locally they point at localhost and in Azure at the App Service URLs
// (or, from Episode 15, at API Management).
public class CatalogClient(HttpClient http)
{
    public async Task<List<ProductDto>> GetProductsAsync(string? category = null) =>
        await http.GetFromJsonAsync<List<ProductDto>>(category is null ? "/products" : $"/products?category={Uri.EscapeDataString(category)}") ?? [];

    public async Task<ProductDto?> GetProductAsync(int id)
    {
        var res = await http.GetAsync($"/products/{id}");
        return res.StatusCode == HttpStatusCode.NotFound ? null : await res.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<ProductDto>();
    }

    public async Task<List<ProductDto>> SearchAsync(string q) =>
        await http.GetFromJsonAsync<List<ProductDto>>($"/search?q={Uri.EscapeDataString(q)}") ?? [];

    public async Task SetImageAsync(int id, string url) =>
        (await http.PutAsJsonAsync($"/products/{id}/image", new { imageUrl = url })).EnsureSuccessStatusCode();
}

public class OrdersClient(HttpClient http)
{
    public async Task<(OrderDto? Order, string? Error)> PlaceAsync(PlaceOrderRequest request)
    {
        var res = await http.PostAsJsonAsync("/orders", request);
        if (res.IsSuccessStatusCode) return (await res.Content.ReadFromJsonAsync<OrderDto>(), null);
        var problem = await res.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>();
        return (null, problem?.Detail ?? "The order could not be placed. Please try again.");
    }

    public async Task<OrderDto?> GetAsync(int id)
    {
        var res = await http.GetAsync($"/orders/{id}");
        return res.StatusCode == HttpStatusCode.NotFound ? null : await res.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<OrderDto>();
    }

    public async Task<List<OrderDto>> ForCustomerAsync(string customerId) =>
        await http.GetFromJsonAsync<List<OrderDto>>($"/customers/{Uri.EscapeDataString(customerId)}/orders") ?? [];
}
