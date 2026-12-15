using Elden.Web.Helpers;
using Elden.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace Elden.Web.Data;

/// <summary>
/// Satılabilir hizmetlerin başlangıç kataloğu. Koda değil tabloya ekilir: fiyat ve KDV
/// oranı mevzuatla ya da kampanyayla değişir, her değişiklik dağıtım gerektirmemeli.
///
/// Koda göre çalışır, tekrar çalıştırılabilir — var olan ürünün fiyatına dokunmaz,
/// yoksa ekler. Böylece elle güncellenmiş fiyat bir sonraki açılışta geri alınmaz.
/// </summary>
public static class ServiceProductSeeder
{
    /// <summary>Öne çıkarma paketleri. Fiyatlar KDV hariçtir.</summary>
    private static readonly (string Code, string Name, string Description, int Days, decimal Price)[] Catalog =
    [
        ("ONE-CIKAR-7", "Öne çıkarma · 7 gün",
            "İlanın 7 gün boyunca listelerin üstünde görünür.", 7, 150m),
        ("ONE-CIKAR-15", "Öne çıkarma · 15 gün",
            "İlanın 15 gün boyunca listelerin üstünde görünür.", 15, 250m),
        ("ONE-CIKAR-30", "Öne çıkarma · 30 gün",
            "İlanın 30 gün boyunca listelerin üstünde görünür.", 30, 400m),
        ("EK-ILAN", $"Ek ilan hakkı · {ListingAllowance.DefaultDays} gün",
            $"Seçtiğin kategoride bir ilan daha açmanı sağlar. {ListingAllowance.DefaultDays} gün geçerlidir.",
            ListingAllowance.DefaultDays, 100m)
    ];

    public static async Task SeedAsync(EldenDbContext db, CancellationToken cancellationToken = default)
    {
        var existing = await db.ServiceProducts
            .Select(p => p.Code)
            .ToListAsync(cancellationToken);

        var order = 1;
        var added = false;

        foreach (var (code, name, description, days, price) in Catalog)
        {
            if (!existing.Contains(code))
            {
                db.ServiceProducts.Add(new ServiceProduct
                {
                    Id = SequentialGuid.Create(),
                    Code = code,
                    Name = name,
                    Description = description,
                    Kind = code == "EK-ILAN" ? ServiceKind.EkIlanHakki : ServiceKind.OneCikarma,
                    DurationDays = days,
                    UnitPrice = price,
                    VatRate = 0.20m,
                    SortOrder = order
                });

                added = true;
            }

            order++;
        }

        if (added)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
