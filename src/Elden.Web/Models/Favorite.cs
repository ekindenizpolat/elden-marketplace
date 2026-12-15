namespace Elden.Web.Models;

/// <summary>Favori kaydı. (UserId, ListingId) bileşik anahtar.</summary>
public class Favorite
{
    public Guid UserId { get; set; }

    public Guid ListingId { get; set; }
    public Listing? Listing { get; set; }

    /// <summary>
    /// Rozetin ve üstü çizili fiyatın ölçüldüğü taban. Favoriye eklerken kaydedilen fiyattır;
    /// <b>her fiyat değişikliğinde bir öncekine ilerler</b> (bkz. <c>FavoriteService.MarkPriceChangedAsync</c>).
    ///
    /// Sabit kalsaydı ikinci değişiklik hâlâ ilk fiyata göre hesaplanırdı: 1.000 → 900 → 800
    /// yolunda kullanıcı "%11 düştü" beklerken "%20 düştü" görürdü. Rozet son hareketi
    /// anlatır, ilanın bütün geçmişini değil — geçmişin tamamı <see cref="PriceHistory"/>'de.
    /// </summary>
    public decimal PriceBaseline { get; set; }

    /// <summary>
    /// Favoriye eklendikten sonra satıcının fiyatı değiştirdiği an. Dolu olduğu sürece
    /// favori kartı vurgulanır ve sol sütunda rozet çıkar; kullanıcı favorilerini
    /// açınca temizlenir — bildirim bir kez gösterilir.
    /// </summary>
    public DateTime? PriceChangedAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
