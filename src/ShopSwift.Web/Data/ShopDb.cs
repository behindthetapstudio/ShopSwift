using Microsoft.EntityFrameworkCore;
using ShopSwift.Web.Models;

namespace ShopSwift.Web.Data;

public class ShopDb(DbContextOptions<ShopDb> options) : DbContext(options)
{
    public DbSet<CartItem> CartItems => Set<CartItem>();

    protected override void OnModelCreating(ModelBuilder b) =>
        b.Entity<CartItem>(c =>
        {
            c.Property(x => x.CartId).HasMaxLength(64);
            c.HasIndex(x => new { x.CartId, x.ProductId }).IsUnique();
        });
}
