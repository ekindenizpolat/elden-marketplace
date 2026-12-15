namespace Elden.Web.Models;

/// <summary>Fatura kimliği: bireysel TCKN ile, kurumsal VKN ile faturalanır.</summary>
public enum BillingKind
{
    Bireysel = 0,
    Kurumsal = 1
}

/// <summary>
/// Faturaya yazılacak kimlik bilgisi. <see cref="ApplicationUser"/> üzerinde <b>tutulmaz</b>:
/// TCKN/VKN kişisel veridir (KVKK) ve kullanıcı özeti neredeyse her ekranda okunuyor —
/// orada dursaydı satıcı kartında, sohbet başlığında, arama sonucunda taşınırdı.
/// Ayrı tabloda durur, yalnızca ödeme ve fatura yolunda okunur.
/// </summary>
public class BillingProfile
{
    /// <summary>Kullanıcı başına tek kayıt; birincil anahtar da budur.</summary>
    public Guid UserId { get; set; }

    public BillingKind Kind { get; set; }

    /// <summary>TCKN (11) ya da VKN (10). Yalnızca rakam saklanır.</summary>
    public required string TaxNumber { get; set; }

    /// <summary>Faturanın kesileceği kişi ya da şirketin tam adı (ERP: Cari Adı).</summary>
    public required string LegalName { get; set; }

    /// <summary>
    /// Vergi dairesi. Kurumsal faturada <b>zorunlu</b>: cari kartı ERP'de bu bilgi olmadan
    /// açılmıyor. Bireyselde istenmez — orada kimlik TCKN'nin kendisidir.
    /// </summary>
    public string? TaxOffice { get; set; }

    /// <summary>e-Fatura açık adres zorunluluğu (ERP: Adres1).</summary>
    public required string Address { get; set; }

    public required string City { get; set; }
    public string? District { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// ERP'deki cari kartın karşılığı: hangi vergi/kimlik numarasının hangi cari koduna
/// düştüğü. Fatura ERP'ye kimlik bilgisiyle değil <b>hesap koduyla</b> gider; kod da
/// kartı bir kez açtığımızda sabitlenir.
///
/// Mükerrer kart açmamak bizim sorumluluğumuz (ERP engellemiyor): numara benzersiz
/// indeksle korunur, aynı anda gelen iki satın almadan ikincisi var olanı kullanır.
/// </summary>
public class ErpAccount : Entity
{
    /// <summary>TCKN (11) ya da VKN (10) — cari kartın kimliği ve bizdeki arama anahtarı.</summary>
    public required string TaxNumber { get; set; }

    /// <summary>ERP cari kodu ("120 01 01 00062"). Öneki ayarda, sırası veritabanı dizisinde.</summary>
    public required string AccountCode { get; set; }

    /// <summary>Kart açılırken gönderilen unvan; sonradan değişse de kod aynı kalır.</summary>
    public required string LegalName { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Kartın ERP'de gerçekten açıldığı an. Boşsa kart yalnızca bizde duruyor demektir —
    /// fatura gönderilmeden önce açılması gerekir (bkz. <c>ErpDispatchService</c>).
    /// </summary>
    public DateTime? SentAt { get; set; }
}

/// <summary>Satılan hizmetin ilana ne yaptığı.</summary>
public enum ServiceKind
{
    /// <summary>İlanı listelerin başına taşır ve süreli olarak öne çıkarır.</summary>
    OneCikarma = 0,

    /// <summary>
    /// Bir kategoride ek ilan hakkı. Her satıcının kategori başına bir ücretsiz ilanı
    /// vardır; fazlası bu hakla açılır. Hak süreli — bkz. <see cref="ListingAllowance"/>.
    /// </summary>
    EkIlanHakki = 1
}

/// <summary>
/// Satın alınmış tek bir ek ilan hakkı. Her satın alma kendi satırıdır: haklar süreli
/// olduğu için tek sayaçta toplanamaz — ayrı zamanlarda alınanların süresi de ayrı biter.
/// Ücretsiz kota koda gömülü (<see cref="FreeQuota"/>); bu tablo yalnızca satın alınanı sayar.
///
/// Süresi dolan satır silinmez: satın almanın kaydıdır, sipariş satırıyla birlikte durur.
/// Hak biterken o hakla açılmış ilan yayından kalkmaz — kota yalnızca <b>yeni</b> ilan
/// açarken bakılır, kullanıcının yayındaki ilanı sonradan düşürülmez.
/// </summary>
public class ListingAllowance : Entity
{
    /// <summary>Kategori başına ücretsiz ilan sayısı — herkeste var, satın alınmaz.</summary>
    public const int FreeQuota = 1;

    /// <summary>
    /// Hakkın kaç gün sürdüğü. Asıl süre satılan üründen (<see cref="ServiceProduct.DurationDays"/>)
    /// gelir; bu değer yalnızca ürün süresiz kurulmuşsa devreye girer — süresiz hak satılmıyor.
    /// </summary>
    public const int DefaultDays = 30;

    public Guid UserId { get; set; }

    /// <summary>Kök kategori dalı ("vasita", "elektronik"). Kota dal düzeyinde tutulur.</summary>
    public required string CategorySlug { get; set; }

    public DateTime GrantedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Hakkın bittiği an. Bu andan sonra kotaya sayılmaz.</summary>
    public DateTime ExpiresAt { get; set; }
}

/// <summary>
/// Satılabilir hizmet. Pazaryerinin kendi hizmetidir — ilanın konusu olan araba ya da
/// telefon değil. Ürünler tabloda durur ki fiyat değişimi kod dağıtımı gerektirmesin.
/// </summary>
public class ServiceProduct : Entity
{
    /// <summary>İnsan tarafından okunur kod ("ONE-CIKAR-7"). Sepet/URL'de bu kullanılır.</summary>
    public required string Code { get; set; }

    public required string Name { get; set; }

    public string? Description { get; set; }

    public ServiceKind Kind { get; set; }

    /// <summary>KDV <b>hariç</b> birim fiyat (ERP: B.Fiyat).</summary>
    public decimal UnitPrice { get; set; }

    /// <summary>Oran olarak KDV (0,20 = %20). Ürün başına tutulur; oran mevzuatla değişir.</summary>
    public decimal VatRate { get; set; } = 0.20m;

    /// <summary>Hizmetin kaç gün süreceği.</summary>
    public int DurationDays { get; set; }

    public bool IsActive { get; set; } = true;

    public int SortOrder { get; set; }

    /// <summary>KDV tutarı — kuruşa yuvarlanır.</summary>
    public decimal VatAmount => decimal.Round(UnitPrice * VatRate, 2, MidpointRounding.AwayFromZero);

    /// <summary>KDV dahil ödenecek tutar.</summary>
    public decimal GrossPrice => UnitPrice + VatAmount;
}

/// <summary>
/// Sepetteki bir satır: "şu ilana şu hizmet". Adet yok — aynı hizmet aynı ilana iki kez
/// eklenemez (benzersiz indeks), ikinci kez eklemek anlamsız olurdu.
/// </summary>
public class CartItem : Entity
{
    public Guid UserId { get; set; }

    public Guid ServiceProductId { get; set; }
    public ServiceProduct? ServiceProduct { get; set; }

    /// <summary>
    /// Hizmetin uygulanacağı ilan. Ek ilan hakkında <c>null</c>'dır: hak satın alınırken
    /// ortada henüz ilan yoktur, hak bir kategoriye yazılır.
    /// </summary>
    public Guid? ListingId { get; set; }
    public Listing? Listing { get; set; }

    /// <summary>Ek ilan hakkının yazılacağı kök kategori; öne çıkarmada <c>null</c>.</summary>
    public string? CategorySlug { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public enum OrderStatus
{
    /// <summary>Oluşturuldu, ödeme bekleniyor.</summary>
    Bekliyor = 0,

    /// <summary>Ödeme onaylandı, hizmetler uygulandı.</summary>
    Odendi = 1,

    /// <summary>Ödeme reddedildi.</summary>
    Basarisiz = 2
}

/// <summary>
/// Sipariş. Fatura bilgileri buraya <b>kopyalanır</b>, profile bağlanmaz: fatura kesildiği
/// andaki bilgiyi taşımalı. Kullanıcı sonra adresini değiştirdiğinde geçmiş faturanın
/// içeriği değişmemeli.
/// </summary>
public class Order : Entity
{
    public Guid UserId { get; set; }

    /// <summary>
    /// Ödeme formuyla birlikte gelen tekillik anahtarı. Aynı anahtarla ikinci kez
    /// gönderilen form yeni tahsilat yapmaz, var olan siparişi döndürür — çift tıklama
    /// ya da geri tuşuyla tekrar gönderme iki kez para çekmesin.
    ///
    /// Benzersiz indeksle korunur: iki istek aynı anda geçerse veritabanı ikincisini
    /// reddeder, kod da o hatayı "zaten ödenmiş" diye okur.
    /// </summary>
    public required string IdempotencyKey { get; set; }

    public OrderStatus Status { get; set; } = OrderStatus.Bekliyor;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PaidAt { get; set; }

    // — fatura kimliği (sipariş anındaki kopyası) —
    public BillingKind BillingKind { get; set; }
    public required string TaxNumber { get; set; }
    public required string LegalName { get; set; }
    public string? TaxOffice { get; set; }
    public required string Address { get; set; }
    public required string City { get; set; }
    public string? District { get; set; }

    /// <summary>
    /// Faturanın kesileceği ERP cari kodu. Sipariş anında çözülür ve burada donar —
    /// kuyrukta bekleyen fatura sonradan başka bir cariye kaymasın.
    /// </summary>
    public string? ErpAccountCode { get; set; }

    // — tutarlar —
    /// <summary>KDV hariç toplam.</summary>
    public decimal Subtotal { get; set; }
    public decimal VatTotal { get; set; }
    public decimal Total { get; set; }

    /// <summary>
    /// Ödeme sağlayıcısının verdiği referans. Kart numarası <b>hiçbir yerde saklanmaz</b>;
    /// yalnızca bu referans ve maskeli son dört hane tutulur.
    /// </summary>
    public string? PaymentReference { get; set; }

    public string? MaskedCard { get; set; }

    /// <summary>Ödeme reddedildiyse sağlayıcının sebebi — kullanıcıya gösterilir.</summary>
    public string? PaymentFailureReason { get; set; }

    // — ERP —
    /// <summary>ERP'ye gidecek fatura paketi (JSON). Uç bağlanana kadar burada bekler.</summary>
    public string? ErpPayloadJson { get; set; }

    public DateTime? ErpSentAt { get; set; }

    public ICollection<OrderLine> Lines { get; set; } = [];
}

/// <summary>
/// Sipariş satırı. Ürün adı ve fiyatı kopyalanır — katalog fiyatı sonra değişse de
/// kesilmiş faturanın satırı sabit kalır.
/// </summary>
public class OrderLine : Entity
{
    public Guid OrderId { get; set; }
    public Order? Order { get; set; }

    public Guid ServiceProductId { get; set; }

    /// <summary>
    /// Hizmetin uygulandığı ilan; ERP fatura açıklamasına referans olarak yazılır.
    /// Ek ilan hakkında <c>null</c> — o satır kategoriyle açıklanır.
    /// </summary>
    public Guid? ListingId { get; set; }

    /// <summary>Ek ilan hakkı satırında hakkın yazıldığı kategori.</summary>
    public string? CategorySlug { get; set; }

    public required string ProductName { get; set; }
    public ServiceKind Kind { get; set; }
    public int DurationDays { get; set; }

    /// <summary>KDV hariç birim fiyat (ERP: B.Fiyat).</summary>
    public decimal UnitPrice { get; set; }
    public decimal VatRate { get; set; }

    /// <summary>Hesaplanmış KDV tutarı (ERP: Kdv). Ayrı kolon — ERP ikisini ayrı istiyor.</summary>
    public decimal VatAmount { get; set; }

    public decimal LineTotal { get; set; }
}
