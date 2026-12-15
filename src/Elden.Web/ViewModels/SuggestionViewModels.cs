namespace Elden.Web.ViewModels;

/// <summary>
/// 1f'in 2. adımındaki "Açıklama öner" sonucu. Metin doğrudan alana yazılmaz —
/// kullanıcı görüp onaylar, sonra düzenleyebilir.
/// </summary>
public record DescriptionSuggestionDto(string Description, int SampleSize);

/// <summary>
/// 1f'in 3. adımındaki "Fiyat öner" sonucu. Aralık veritabanındaki benzer ilanlardan
/// gelir, nokta fiyatı model aralığın içinden seçer — dışına çıkarsa sunucu kırpar.
/// </summary>
public record PriceSuggestionDto(
    decimal Price,
    decimal Low,
    decimal High,
    decimal Median,
    int SampleSize,
    /// <summary>Modelin tek cümlelik Türkçe gerekçesi.</summary>
    string Reason,
    /// <summary>Karşılaştırmanın hangi daralıkta yapıldığı: "iPhone 13 128 GB", "Telefon" …</summary>
    string Basis);
