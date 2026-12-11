using Microsoft.EntityFrameworkCore;
using ShopSwift.Web.Models;

namespace ShopSwift.Web.Data;

public class ShopDb(DbContextOptions<ShopDb> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<CartItem> CartItems => Set<CartItem>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderLine> OrderLines => Set<OrderLine>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Product>(p =>
        {
            p.Property(x => x.Name).HasMaxLength(120);
            p.Property(x => x.Category).HasMaxLength(60);
            p.Property(x => x.Description).HasMaxLength(2000);
            p.Property(x => x.Price).HasPrecision(10, 2);
            p.HasIndex(x => x.Category);
        });

        b.Entity<CartItem>(c =>
        {
            c.Property(x => x.CartId).HasMaxLength(64);
            c.HasIndex(x => new { x.CartId, x.ProductId }).IsUnique();
        });

        b.Entity<Order>(o =>
        {
            o.Property(x => x.CustomerName).HasMaxLength(120);
            o.Property(x => x.CustomerEmail).HasMaxLength(200);
            o.Property(x => x.ShippingAddress).HasMaxLength(500);
            o.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            o.Ignore(x => x.Total);
            o.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.OrderId);
        });

        b.Entity<OrderLine>(l =>
        {
            l.Property(x => x.ProductName).HasMaxLength(120);
            l.Property(x => x.UnitPrice).HasPrecision(10, 2);
        });
    }
}
