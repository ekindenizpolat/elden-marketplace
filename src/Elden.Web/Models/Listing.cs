using Elden.Web.Helpers;
using NetTopologySuite.Geometries;
using System.ComponentModel.DataAnnotations.Schema;

namespace Elden.Web.Models;

/// <summary>Satılık ilan. Platform içi ödeme/kargo yok; iletişim mesajlaşma üzerinden.</summary>
public class Listing : Entity, IAuditable
{
    /// <summary>
    /// Kullanıcıya gösterilen kalıcı ilan numarası. Tam Guid değerinden bire bir
    /// türetildiği için eski ve yeni bütün ilanlarda benzersizdir.
    /// </summary>
    [NotMapped]
    public string ListingNumber => $"PZ-{Id:N}".ToUpperInvariant();

    /// <summary>
    /// İlan numarasını kimliğe geri çevirir — üretimin tersi, bu yüzden burada duruyor.
    ///
    /// Numarayı okuyan insan onu tek parça saymıyor: "PZ-" önekini yazmayabilir, aradan
    /// tire koyabilir (Guid'i olduğu gibi yapıştırmak da öyle), boşluk bırakabilir.
    /// Hepsi aynı ilanı gösterdiğine göre hepsi kabul edilir; kalan 32 haneyi Guid çözer.
    /// </summary>
    public static bool TryParseNumber(string? value, out Guid id)
    {
        id = Guid.Empty;

        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var text = value.Trim();

        if (text.StartsWith("PZ-", StringComparison.OrdinalIgnoreCase))
        {
            text = text[3..];
        }

        Span<char> digits = stackalloc char[32];
        var length = 0;

        foreach (var character in text)
        {
            if (character is '-' or ' ' or '_')
            {
                continue;
            }

            if (length == digits.Length || !Uri.IsHexDigit(character))
            {
                return false;
            }

            digits[length++] = character;
        }

        return length == digits.Length && Guid.TryParseExact(new string(digits), "N", out id);
    }

    public required string Title { get; set; }
    public required string Description { get; set; }

    /// <summary>Rota: /ilan/{slug}-{id}. Başlıktan üretilir, benzersiz olmak zorunda değil.</summary>
    public required string Slug { get; set; }

    public decimal Price { get; set; }
    public string Currency { get; set; } = "TRY";
    public bool IsNegotiable { get; set; }

    /// <summary>
    /// Kategoriye bağlı: telefonda zorunlu, otomobilde boş. Otomobilin durumu
    /// hasar kaydı, boyalı parça ve km üzerinden okunur (bkz. <see cref="CarDetail"/>).
    /// </summary>
    public ListingCondition? Condition { get; set; }
    public ListingStatus Status { get; set; } = ListingStatus.Taslak;
    public DeliveryOption Delivery { get; set; } = DeliveryOption.Elden;

    /// <summary>Taslakta boş olabilir — kategori 2. adımda seçilir. Yayında zorunlu.</summary>
    public Guid? CategoryId { get; set; }

    public Category? Category { get; set; }

    /// <summary>Satıcının Identity kullanıcı kimliği (Domain, Identity'ye bağımlı değildir).</summary>
    public Guid SellerId { get; set; }

    public required string City { get; set; }
    public required string District { get; set; }

    /// <summary>
    /// WGS84 (SRID 4326) nokta — "5 km çevresi" filtresi buna dayanır.
    /// Daima <see cref="Geo.CreatePoint"/> ile üretin; SRID 0 geography sütununda hata verir.
    /// </summary>
    public Point? Location { get; set; }

    public int ViewCount { get; set; }

    /// <summary>Öne çıkarma zamanı; listeleme sıralaması bunu CreatedAt'e tercih eder.</summary>
    public DateTime? BumpedAt { get; set; }

    /// <summary>
    /// Satın alınmış öne çıkarma hizmetinin bitiş tarihi. Geçmişse hizmet sona ermiştir —
    /// ayrı bir temizlik işi gerekmez, sorgular tarihi "şimdi" ile karşılaştırır.
    /// </summary>
    public DateTime? FeaturedUntil { get; set; }

    public DateTime? PublishedAt { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public DateTime? SoldAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    /// <summary>
    /// Yönetim ilanı yayından kaldırdıysa gerekçesi. Satıcı "İlanlarım" ekranında bunu
    /// görür: sebebini söylemeden kaldırılan ilan, satıcının aynı hatayı tekrarlamasından
    /// başka bir şeye yaramıyor.
    /// </summary>
    public string? ModerationNote { get; set; }

    /// <summary>Yönetimin ilana en son dokunduğu an (kaldırma ya da geri alma).</summary>
    public DateTime? ModeratedAt { get; set; }

    /// <summary>Order alanına göre sıralı; ilk fotoğraf kapaktır.</summary>
    public ICollection<ListingPhoto> Photos { get; set; } = [];

    /// <summary>Henüz modellenmemiş kategoriler için serbest alan torbası.</summary>
    public ICollection<ListingAttribute> Attributes { get; set; } = [];

    /// <summary>Otomobil kategorisindeyse dolu.</summary>
    public CarDetail? Car { get; set; }

    /// <summary>Telefon kategorisindeyse dolu.</summary>
    public PhoneDetail? Phone { get; set; }

    /// <summary>Masaüstü, dizüstü veya bilgisayar bileşeni kategorisindeyse dolu.</summary>
    public ComputerDetail? Computer { get; set; }

    /// <summary>Dışarıdan aktarıldıysa kaynak künyesi.</summary>
    public ListingImport? Import { get; set; }

    public ICollection<PriceHistory> PriceHistory { get; set; } = [];

    /// <summary>Fiyatı değiştirir ve geçmişe yeni bir kayıt düşer ("%12 düştü" rozeti bundan).</summary>
    public void ChangePrice(decimal newPrice, DateTime utcNow)
    {
        if (newPrice <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(newPrice), "Fiyat sıfırdan büyük olmalı.");
        }

        if (newPrice == Price)
        {
            return;
        }

        Price = newPrice;
        UpdatedAt = utcNow;
        PriceHistory.Add(new PriceHistory { ListingId = Id, Price = newPrice, ChangedAt = utcNow });
    }
}
