using Elden.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace Elden.Web.Data;

/// <summary>
/// Kullanılabilen kategori ağacını ekler. Otomobil, telefon ve bilgisayar tiplenmiş detay
/// tablolarını kullanır.
/// Slug'a göre çalışır, tekrar çalıştırılabilir.
/// </summary>
public static class CategorySeeder
{
    public static async Task SeedAsync(EldenDbContext db, CancellationToken cancellationToken = default)
    {
        var existing = await db.Categories.ToDictionaryAsync(c => c.Slug, cancellationToken);

        var vehicles = Ensure(db, existing, CategorySlugs.Vehicles, "Vasıta", "car", null, 1);
        Ensure(db, existing, CategorySlugs.Cars, "Otomobil", "car-profile", vehicles.Id, 1);

        var electronics = Ensure(db, existing, CategorySlugs.Electronics, "Elektronik", "device-mobile", null, 2);
        var phones = Ensure(db, existing, CategorySlugs.Phones, "Telefon", "device-mobile", electronics.Id, 1);
        Ensure(db, existing, CategorySlugs.AndroidPhones, "Android Telefon", "android-logo", phones.Id, 1);
        Ensure(db, existing, CategorySlugs.IPhones, "iPhone", "apple-logo", phones.Id, 2);
        var computers = Ensure(db, existing, CategorySlugs.Computers, "Bilgisayar", "laptop", electronics.Id, 2);
        Ensure(db, existing, CategorySlugs.DesktopComputers, "Masaüstü Bilgisayar", "desktop", computers.Id, 1);
        Ensure(db, existing, CategorySlugs.LaptopComputers, "Dizüstü Bilgisayar", "laptop", computers.Id, 2);
        Ensure(db, existing, CategorySlugs.ComputerComponents, "Bilgisayar Bileşenleri", "cpu", computers.Id, 3);

        await db.SaveChangesAsync(cancellationToken);
    }

    private static Category Ensure(
        EldenDbContext db,
        Dictionary<string, Category> existing,
        string slug,
        string name,
        string icon,
        Guid? parentId,
        int sortOrder)
    {
        if (existing.TryGetValue(slug, out var category))
        {
            category.Name = name;
            category.Icon = icon;
            category.ParentId = parentId;
            category.SortOrder = sortOrder;
            return category;
        }

        category = new Category
        {
            Name = name,
            Slug = slug,
            Icon = icon,
            ParentId = parentId,
            SortOrder = sortOrder
        };

        db.Categories.Add(category);
        existing[slug] = category;
        return category;
    }
}
