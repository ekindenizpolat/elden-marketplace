# Teslim Paketi: Elden — ikinci el pazaryeri (Web UI)

## Hızlı kurulum (depoyu yeni klonladıysan)

Gerekenler: **.NET SDK 9** ve yerel bir **SQL Server** örneği (2016+). Docker kullanılmıyor.
Veritabanı depoda değil — aşağıdaki dört adımla sıfırdan kurulur. CSV verileri depoda,
ayrıca indirmene gerek yok.

```bash
dotnet tool restore
```

```bash
sqllocaldb create EldenLocalDb
sqlcmd -S "(localdb)\EldenLocalDb" -E -Q "IF DB_ID('Elden') IS NULL CREATE DATABASE Elden COLLATE Turkish_100_CI_AS;"
```

```bash
dotnet dotnet-ef database update --project src/Elden.Web
```

```bash
dotnet run --project tools/Elden.DataImport
```

Sonra `dotnet run --project src/Elden.Web` ile aç.

**Bağlantı dizen farklıysa:** varsayılan `Server=(localdb)\EldenLocalDb` (projeye ayrılmış LocalDB örneği, Windows kimlik doğrulaması).
SQL Express ya da LocalDB kullanıyorsan iki yeri birden ayarla — uygulama `appsettings.json`
içindeki `ConnectionStrings:Default`'u, `dotnet-ef` ve içe aktarma aracı ise `ELDEN_DB` ortam
değişkenini okur. `appsettings.json`'u değiştirmek yerine user-secrets önerilir:

```bash
dotnet user-secrets --project src/Elden.Web set "ConnectionStrings:Default" "Server=.\\SQLEXPRESS;Database=Elden;Trusted_Connection=True;TrustServerCertificate=True"
```

Ayrıntılar, sık karşılaşılan tuzaklar ve ekran ekran ne test edileceği: **`docs/development.md`**.
Sıradaki işler: **`plans.md`**.

## Genel bakış
Bu paket, Türkçe bir ikinci el pazaryeri web sitesinin yüksek çözünürlüklü (hi-fi) arayüz tasarımlarını içerir:
masaüstü ve mobil için ana sayfa, arama/liste, ilan detayı (iki alternatif), ilan verme akışı, satıcı profili,
mesajlaşma, favoriler, "ilanlarım" paneli ve hesap ekranları (giriş, kayıt, şifre sıfırlama).

İş modeli: **sadece ilan** — platform içi ödeme veya kargo yok. Alıcı ile satıcı mesajlaşma üzerinden anlaşır.

## Bu dosyalar hakkında
`design/` içindeki HTML dosyaları **tasarım referansıdır**, üretime kopyalanacak kod değildir.
Amaç: bu tasarımları hedef .NET projesinde, projenin kendi mimarisi ve bileşen yapısıyla **yeniden üretmek**.
`Elden Pazar.dc.html` tek bir sayfada tüm ekranları yan yana gösteren bir tasarım tuvalidir; her ekran
`.dv-opt` kimliğiyle (1a, 1b, … 2d) etiketlenmiştir.

## Fidelity
**Yüksek (hi-fi).** Renkler, tipografi, boşluklar ve etkileşim durumları nihai. Piksel düzeyinde
sadık kalınmalı. Ürün fotoğrafları çizgili placeholder olarak bırakıldı — gerçek görsellerle değiştirilecek.

---

## Önerilen .NET mimarisi

Tasarımlar herhangi bir .NET web yığınında uygulanabilir. Üç makul seçenek:

| Seçenek | Ne zaman | Not |
|---|---|---|
| **ASP.NET Core MVC + Razor Pages** (önerilen) | SEO kritik (ilan sayfaları Google'dan trafik alır) | Sunucuda render, hızlı ilk boyama; etkileşim için ufak JS / htmx |
| **Blazor Web App (SSR + interactive islands)** | Ekip C# ağırlıklı, SPA hissi isteniyor | `@rendermode InteractiveServer` sadece mesajlaşma/filtre gibi adalarda |
| **ASP.NET Core Web API + React/Vue** | Ayrı mobil uygulama da gelecekse | Tasarımlar zaten bileşen bazlı |

Bu README, **ASP.NET Core 8/9 MVC + Razor** varsayımıyla yazıldı; Blazor'da aynı bileşen listesi
`.razor` bileşenlerine birebir karşılık gelir.

### Çözüm yapısı

> **Uygulama kararı (bu depo):** katmanlı çok projeli yapı yerine **tek proje, düz MVC**
> tercih edildi. Aşağıdaki ağaç bu depodaki gerçek yapıdır.

```
Elden.sln
├─ src/Elden.Web            → ASP.NET Core MVC — tek uygulama projesi
│   ├─ Models/              → EF varlıkları: Listing, Category, Conversation, Message, Favorite, Review, ApplicationUser
│   ├─ ViewModels/          → view modelleri, DTO'lar, DataAnnotations'lı form modelleri
│   ├─ Data/                → EldenDbContext, Configurations/, Migrations/, CategorySeeder
│   ├─ Services/            → iş mantığı: ListingService, SearchService, DraftService, AccountService …
│   ├─ Helpers/             → Slug, Geo, SequentialGuid, TurkishPhone, Result, SearchUrl
│   ├─ Controllers/  Views/  Hubs/  TagHelpers/  Formatting/
│   └─ wwwroot/             → nocturne.css, Inter, Phosphor sprite
├─ tools/Elden.DataImport   → letgo CSV'lerini veritabanına aktaran konsol aracı
└─ tests/Elden.Web.Tests
```

Denetleyici → servis → `EldenDbContext` zinciri düzdür: aracı (mediator), depo (repository)
ya da ayrı bir uygulama katmanı yok.

### Teknoloji önerileri

> **Uygulama kararı (bu depo):** veritabanı **SQL Server**, Docker kullanılmıyor. Aşağıdaki PostgreSQL
> önerileri tarihsel kayıt olarak bırakıldı; geçerli kurulum için `docs/development.md` dosyasına bakın.

- **Veritabanı:** ~~PostgreSQL~~ → SQL Server + EF Core. Konum sorguları `geography` tipi + NetTopologySuite ile — "5 km çevresi" filtresi buna dayanır.
- **Arama:** SQL Server Full-Text Search (Türkçe word breaker, LCID 1055); kurulu değilse başlangıçta `LIKE` tabanlı arama.
- **Kimlik:** ASP.NET Core Identity + Google/Apple external login (tasarımda ikisi de var) + SMS doğrulama (6 haneli kod).
- **Mesajlaşma:** SignalR hub (`/hubs/chat`) — canlı mesaj, "yazıyor", okundu bilgisi.
- **Görseller:** S3 uyumlu depo (MinIO/R2) + ImageSharp ile 4 boyut (thumb 96, card 480, detail 1200, orijinal), WebP.
- **Arka plan işleri:** Hangfire — fiyat düşüşü bildirimleri, ilan süresi dolması, kayıtlı arama uyarıları.

---

## Veri modeli (özet)

```csharp
class Listing {
  Guid Id; string Title; string Description; decimal Price; string Currency = "TRY";
  ListingCondition Condition;        // Sifir, SifirAyarinda, AzKullanilmis, IyiDurumda, Yipranmis
  ListingStatus Status;              // Taslak, Yayinda, Satildi, SuresiDoldu, Reddedildi
  Guid CategoryId; Guid SellerId;
  string District; string City; Point Location;   // NetTopologySuite
  bool IsNegotiable; DeliveryOption Delivery;     // Elden, Kargo, Ikisi
  int ViewCount; DateTime CreatedAt; DateTime? BumpedAt;
  List<ListingPhoto> Photos;         // Order alanı ile sıralı, ilk foto kapak
  List<ListingAttribute> Attributes; // Malzeme, Ölçü gibi kategoriye özel alanlar
}
class PriceHistory { Guid ListingId; decimal Price; DateTime ChangedAt; } // "%12 düştü" rozeti bundan
class Conversation { Guid Id; Guid ListingId; Guid BuyerId; Guid SellerId; DateTime LastMessageAt; }
class Message { Guid Id; Guid ConversationId; Guid SenderId; string Body; MessageType Type; DateTime SentAt; DateTime? ReadAt; }
class Favorite { Guid UserId; Guid ListingId; decimal PriceAtSave; }  // fiyat düşüşü karşılaştırması
class SavedSearch { Guid UserId; string Query; string FiltersJson; bool NotifyOnNew; }
class Review { Guid Id; Guid SellerId; Guid AuthorId; Guid ListingId; int Rating; string Body; }
```

---

## Ekranlar ve rotalar

| ID | Ekran | Rota | Controller/Action |
|---|---|---|---|
| 1a | Ana sayfa | `/` | HomeController.Index |
| 1b | Arama — grid + filtre sütunu | `/ara?q=&kategori=&min=&max=&durum=&km=` | SearchController.Index |
| 1c | Arama — liste + harita | `/ara?gorunum=harita` | aynı action, farklı view |
| 1d | İlan detayı (klasik) | `/ilan/{slug}-{id}` | ListingController.Detail |
| 1e | İlan detayı (tam genişlik galeri) | aynı rota, A/B varyantı | — |
| 1f | İlan verme akışı (3 adım) | `/ilan-ver` | ListingController.Create |
| 1g | Satıcı profili | `/satici/{username}` | SellerController.Profile |
| 1h | Mesajlaşma | `/mesajlar/{conversationId?}` | MessagesController |
| 1i | Favoriler | `/favorilerim` | FavoritesController |
| 1j | İlanlarım paneli | `/ilanlarim?durum=yayinda` | MyListingsController |
| 1k | Mobil (ana, detay, sohbet) | responsive — ayrı rota yok | — |
| 2a | Giriş | `/giris` | AccountController.Login |
| 2b | Kayıt | `/kayit` | AccountController.Register |
| 2c | Şifre sıfırlama (3 adım) | `/sifre-sifirla`, `/sifre-sifirla/kod`, `/sifre-sifirla/yeni` | AccountController |
| 2d | Mobil hesap ekranları | responsive | — |

Her ekranın tam yerleşimi, ölçüsü ve metni için `design/Elden Pazar.dc.html` içindeki ilgili
`id="1b"` gibi bloğa bakın — kaynak, ölçülerin tek doğruluk kaynağıdır.

---

## Tasarım sistemi (Nocturne)

`design/nocturne.css` doğrudan `wwwroot/css/` altına kopyalanabilir. Tüm renk/boşluk/yarıçap
değerleri CSS değişkenidir; **hiçbir hex değeri elle yazılmamalı**.

**Renkler**
- Zemin `--color-bg` #161826 · yüzey `--color-surface` #232532 · metin `--color-text` #e9e9ed
- Aksan `--color-accent` #9184d9 (yalnızca çizgi, kenarlık, ikon ve küçük dolgu — geniş alan doldurma yok)
- 100–900 nötr ve aksan rampaları mevcut; koyu zeminde dolgular 700–900, metinler 100–300.
- Ayırıcı `--color-divider`

**Tipografi** — Inter. Başlıklar 500 ağırlık (daha kalın kullanma). h1 42 / h2 32 / h3 25 / h4 20 / gövde 15px, satır yüksekliği 1.55.

**Boşluk** — `--space-1..8` (2.8 / 5.6 / 8.4 / 11.2 / 16.8 / 22.4 px). Yarıçap `--radius-sm|md|lg` = 4 / 8 / 14 px.

**Bileşen sınıfları** — `.btn` (+`.btn-primary` = aksan konturlu, dolgusuz; `.btn-secondary`, `.btn-ghost`, `.btn-icon`, `.btn-block`), `.tag` (+`-accent`, `-neutral`, `-outline`), `.card` + `.elev-sm|md|lg`, `.input`, `.field`, `.radio`, `.seg`, `.nav`, `.table`, `.dialog`, `.hr`.

**Durumlar** — hover aksan tonlaması, `:focus-visible` = 2px aksan kontur (tarayıcı varsayılanı asla bırakılmaz), disabled %45 opaklık. Bunlar CSS'te hazır; view'da yeniden tanımlama.

**İkonlar** — Phosphor Icons. .NET tarafında ya `@phosphor-icons/web` CDN'i ya da SVG sprite olarak gömün.

### Tasarımdan gelen özel bileşenler (CSS'te yok, siz yazacaksınız)
| Sınıf | Ne | Nerede |
|---|---|---|
| `.lc` | İlan kartı (hover'da aksan kenar) | 1a, 1b, 1g, 1i |
| `.ph-img` | Görsel placeholder — **gerçek `<img>` ile değişecek** | her yerde |
| `.fav` | Kart üzerindeki kalp düğmesi (30×30, 8px yarıçap) | ilan kartları |
| `.catt` | Kategori kutucuğu | 1a |
| `.phone` | Yalnızca sunum çerçevesi — **üretime taşınmaz** | 1k, 2d |

---

## Etkileşim ve davranış notları

- **Favori kalbi:** optimistic UI; oturum yoksa giriş modalı.
- **Filtreler:** her değişiklikte URL query güncellenir (paylaşılabilir/geri tuşu çalışır); sonuç alanı kısmi güncellenir (htmx / Blazor `InteractiveServer`).
- **Harita görünümü (1c):** liste ve harita çift yönlü senkron; "Bu alanda ara" düğmesi harita hareket edince belirir. Fiyat pinleri: seçili pin aksan dolgulu, diğerleri yüzey rengi + kenarlık.
- **İlan verme (1f):** 3 adım, her adımda otomatik taslak kaydı; sağdaki önizleme kartı formla canlı senkron; fotoğraflar sürükle-bırak sıralanır, ilki kapak; fiyat önerisi kategoriye göre son 90 günün satış medyanından.
- **Mesajlaşma (1h):** SignalR; hazır yanıt çipleri ("Hâlâ duruyor mu?" vb.) tıklanınca mesaj kutusuna yazılır; ilan kartı sohbetin bağlamında sağ sütunda sabit.
- **Fiyat düşüşü rozeti (1i):** `Favorite.PriceAtSave` ile güncel fiyat karşılaştırması; %5+ düşüşte rozet ve bildirim.
- **Satıldı kartı:** %55 opaklık + "Satıldı" örtüsü, tıklanınca benzer ilanlar.
- **Doğrulama (2b):** e-posta biçimi + benzersizlik (canlı, debounce 400 ms), TR telefon maskesi, şifre ≥8 karakter/rakam/büyük harf — 4 bölmeli güç göstergesi.
- **Kod ekranı (2c/2d):** 6 ayrı input, otomatik ilerleme ve yapıştırma desteği, 60 sn geri sayımlı yeniden gönder, 10 dk geçerlilik.
- **Responsive kırılımlar:** <768 mobil (2 sütun kart grid + alt tab bar), 768–1199 tablet (3 sütun), ≥1200 masaüstü (4 sütun, filtre sütunu görünür).

## Erişilebilirlik
- Aksan/zemin kontrastı 3:1 — gövde metninde aksan rengi kullanma, `--color-accent-300` kullan.
- Mobil dokunma hedefleri ≥44px.
- Kalp, paylaş, ikon düğmelerine `aria-label`; kart tüm alanı link, ikon düğmeleri ayrı buton (iç içe `<a>` yok).

## Varlıklar
- Ürün fotoğrafları: yok — `.ph-img` placeholder'ları gerçek görsellerle değişecek.
- İkonlar: Phosphor Icons (MIT).
- Yazı tipi: Inter (Google Fonts, OFL) — üretimde self-host önerilir.

## Dosyalar
- `design/Elden Pazar.dc.html` — tüm ekranların tasarım tuvali (tarayıcıda açılır)
- `design/nocturne.css` — tasarım sistemi (token + bileşen katmanı)
- `CLAUDE.md` — Claude Code'un depoda okuyacağı kalıcı kurallar

---

## Claude Code ile nasıl başlanır

```bash
mkdir elden && cd elden
unzip ~/Downloads/design_handoff_elden_marketplace.zip -d docs/design
cp docs/design/CLAUDE.md ./CLAUDE.md
claude
```

Sonra sırayla şu istemleri verin (küçük parçalar hâlinde ilerleyin, her adımda derleyip çalıştırın):

1. `docs/design/README.md` dosyasını oku. Önerilen çözüm yapısını kur: .NET 9 solution, Web/Application/Domain/Infrastructure projeleri, EF Core + PostgreSQL, Identity. Sadece iskelet ve migration — sayfa yok.
2. `docs/design/nocturne.css` dosyasını `wwwroot/css/` altına al, `_Layout.cshtml` içinde bağla, Inter'i self-host et, Phosphor ikonlarını ekle. Boş bir sayfada butonları/kartları render edip tasarım sistemini doğrula.
3. Hesap ekranlarını uygula (README'deki 2a, 2b, 2c). Tasarım tuvalindeki `id="2a"` bloğunu birebir referans al.
4. İlan listeleme + arama (1b) ve ilan detayı (1d). Önce seed veriyle, arama filtrelerini URL query üzerinden.
5. İlan verme akışı (1f), sonra favoriler (1i) ve ilanlarım (1j).
6. En son mesajlaşma (1h) — SignalR hub'ı ile.

İpucu: her adımda Claude Code'a "`docs/design/Elden Pazar.dc.html` içindeki `id=\"1b\"` bloğuna
piksel düzeyinde sadık kal, yeni renk veya boşluk değeri uydurma" deyin.
