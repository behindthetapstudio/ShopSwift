using ShopSwift.Web.Models;

namespace ShopSwift.Web.Data;

// A small demo catalog so the store has something to sell on first run.
public static class SeedData
{
    public static void EnsureSeeded(ShopDb db)
    {
        if (db.Products.Any()) return;

        db.Products.AddRange(
            P("Filter Coffee Kit", "Steel filter, tumbler and davara. Brews two cups.", "Kitchen", 899m, 40),
            P("Masala Chai Blend", "250 g of strong CTC tea with cardamom and ginger.", "Kitchen", 249m, 120),
            P("Cotton Kurta", "Breathable cotton, relaxed fit. Indigo.", "Clothing", 1299m, 25),
            P("Running Shoes", "Light, cushioned, made for daily 5K runs.", "Footwear", 2999m, 18),
            P("Wireless Earbuds", "24-hour battery with the case. Fits small ears too.", "Electronics", 1999m, 30),
            P("Laptop Backpack", "Fits 15.6\" laptops. Rain cover included.", "Bags", 1599m, 22),
            P("Desk Lamp", "Warm LED with three brightness levels.", "Home", 749m, 35),
            P("Clean Code Notebook", "A5 dotted notebook for system design sketches.", "Stationery", 199m, 200));

        db.SaveChanges();
    }

    private static Product P(string name, string description, string category, decimal price, int stock) => new()
    {
        Name = name,
        Description = description,
        Category = category,
        Price = price,
        Stock = stock
    };
}
