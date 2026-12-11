using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;

namespace ShopSwift.Web.Services;

// Each browser gets a random cart id, kept in protected (encrypted) local storage.
// Local storage only works once the page is interactive, so pages call this from OnAfterRenderAsync.
public class CartIdProvider(ProtectedLocalStorage storage)
{
    private const string Key = "shopswift-cart-id";
    private string? _cartId;

    public async Task<string> GetAsync()
    {
        if (_cartId is not null) return _cartId;

        var stored = await storage.GetAsync<string>(Key);
        if (stored.Success && !string.IsNullOrEmpty(stored.Value))
            return _cartId = stored.Value;

        _cartId = Guid.NewGuid().ToString("N");
        await storage.SetAsync(Key, _cartId);
        return _cartId;
    }
}
