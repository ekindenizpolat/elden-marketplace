# Elden — proje kuralları

## Ürün
Türkçe ikinci el pazaryeri. Sadece ilan modeli: platform içi ödeme ve kargo yok, alıcı-satıcı mesajlaşarak anlaşır.
Arayüz metinleri **Türkçe ve samimi "sen" dilinde** yazılır. Kod, sınıf adları ve commit mesajları İngilizce.

## Tasarım kaynağı
- Ölçü, renk ve metnin tek doğruluk kaynağı: `docs/design/Elden Pazar.dc.html` (ekran kimlikleri 1a–1k, 2a–2d).
- Tasarım sistemi: `docs/design/nocturne.css` → `wwwroot/css/nocturne.css`.
- **Asla** yeni hex renk, yeni font veya yeni boşluk değeri uydurma. Her değer `var(--color-*)`, `var(--space-*)`, `var(--radius-*)`, `var(--shadow-*)` üzerinden gelir.
- Butonlarda birincil aksiyon **konturludur, dolgulu değil** (`.btn.btn-primary`). Başlıklar 500 ağırlığı geçmez.
- Aksan rengi (#9184d9) geniş alan doldurmaz; çizgi, kenarlık, ikon ve küçük rozetlerde kullanılır.
- Gövde metninde aksan rengi kullanma (kontrast 3:1) — `--color-accent-300`.
- İkonlar: Phosphor. Başka ikon seti ekleme. Kullanım: `<icon name="heart" size="20" />` tag helper'ı
  (`wwwroot/icons/phosphor.svg` sprite'ı). Yeni bir ikon gerekirse sprite'a eklenir — CDN'e gidilmez.
- Inter self-host: `wwwroot/fonts/*.woff2` + `wwwroot/css/fonts.css`. `nocturne.css`'teki uzak
  `@import` bilinçli olarak kaldırıldı; başka hiçbir sapma yok.

## Kategori kapsamı
- Şu an yalnızca **otomobil** (`vasita/otomobil`) ve **telefon** (`elektronik/telefon/{android,iphone}`)
  modellendi; her birinin kendi detay tablosu var (`CarDetail`, `PhoneDetail`).
- Diğer kategoriler bilinçli olarak yok — tabloları sonra kararlaştırılacak. O zamana kadar
  `ListingAttribute` torbası yalnızca modellenmemiş kategoriler için.
- `Listing.Condition` nullable: telefonda dolu, otomobilde boş. Otomobilin durumu hasar kaydı,
  boyalı parça ve km üzerinden okunur — 5 kademeli etikete zorlama.

## Mimari
- **Tek proje, düz MVC:** `src/Elden.Web`. Ayrı katman projesi yok — yeni bir sınıf kütüphanesi ekleme.
  - `Models/` → EF varlıkları ve enum'lar (`Listing`, `Category`, `ApplicationUser` …)
  - `ViewModels/` → view'ların gördüğü modeller, DTO'lar ve form modelleri
  - `Data/` → `EldenDbContext`, `Configurations/`, `Migrations/`, `CategorySeeder`
  - `Services/` → iş mantığı; ekran başına bir servis (`SearchService`, `DraftService`, `AccountService` …)
  - `Helpers/` → `Slug`, `Geo`, `SequentialGuid`, `TurkishPhone`, `Result`, `SearchUrl`
  - `Controllers/`, `Views/`, `Hubs/`, `TagHelpers/`, `Formatting/`
- Denetleyici servisi doğrudan enjekte eder ve çağırır. Aracı (mediator), depo (repository) ya da
  `IApplicationDbContext` gibi soyutlama katmanı ekleme — servisler `EldenDbContext`'i doğrudan kullanır.
- EF Core + **SQL Server** (konum sorguları `geography` tipi + NetTopologySuite ile). Migration'lar `Data/Migrations`.
- Docker kullanılmaz — yerel SQL Server örneğine bağlanılır. PostgreSQL/PostGIS'e özgü hiçbir şey ekleme
  (`jsonb`, `tsvector`, `gist`, `HasPostgresExtension`).
- Guid birincil anahtarlar `SequentialGuid.Create()` ile üretilir (kümelenmiş indeks parçalanmasını önler).
  Anahtarı uygulama ürettiği için `Entity` türevlerinde `ValueGenerated.Never` ayarlıdır — kaldırma:
  navigasyon üzerinden eklenen yeni kayıt INSERT yerine UPDATE edilir.
- Konum noktaları daima `Geo.CreatePoint(boylam, enlem)` ile üretilir — SRID 0 `geography` sütununda hata verir.
- Kimlik: ASP.NET Core Identity, Google + Apple external login, SMS doğrulama.
- Canlı mesajlaşma: SignalR (`/hubs/chat`).
- Arka plan işleri: Hangfire.
- Validasyon: **DataAnnotations + `ModelState`**. Kurallar form view model'inde durur
  (`[Required]`, `[StrongPassword]`, `[ListingPrice]` …); denetleyici `ModelState.IsValid` ile bakar.
  Beklenen başarısızlıklar (yanlış şifre, dolu e-posta) servisten `Result` olarak döner, istisna değil.

## Kod tarzı
- Nullable reference types açık, `TreatWarningsAsErrors`.
- Controller ince: model bağla, servisi çağır, view döndür. Sorgu ve iş mantığı `Services/` içinde.
- View'lar partial'lara bölünür: `_ListingCard.cshtml`, `_FilterSidebar.cshtml`, `_Nav.cshtml`, `_ConversationRow.cshtml`.
- Rotalar Türkçe ve slug'lı: `/ilan/{slug}-{id}`, `/ara`, `/ilan-ver`, `/satici/{username}`.
- Para: `decimal`, TRY, `tr-TR` kültürüyle biçimlendir ("2.450 TL").
- Tarih/saat UTC saklanır, kullanıcıya göreli gösterilir ("2 sa önce").

## Erişilebilirlik
- Dokunma hedefleri ≥44px. Her ikon düğmesinde `aria-label`.
- `:focus-visible` halkası CSS'te tanımlı — kaldırma, üzerine yazma.
