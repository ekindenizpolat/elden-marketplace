# Geliştirme kurulumu

## Gereksinimler
- .NET SDK 9
- Yerel SQL Server örneği (2016+; uzamsal indeks ve `geography` tipi için yeterli). Docker kullanılmaz.

## Veritabanı

Bağlantı dizesi `src/Elden.Web/appsettings.json` → `ConnectionStrings:Default`.
Varsayılan: projeye ayrılmış LocalDB (`Server=(localdb)\EldenLocalDb`), Windows kimlik doğrulaması, veritabanı adı `Elden`.

`dotnet ef` komutları `ELDEN_DB` ortam değişkenini de okur; tanımlı değilse aynı varsayılana düşer.

### 1. Veritabanını Türkçe harmanlama ile oluştur

Sunucu harmanlaması `SQL_Latin1_General_CP1_CI_AS` ise "İstanbul" / "istanbul" ve `ı`, `ş`, `ğ`
karşılaştırmaları yanlış çalışır. Veritabanını bir kez şu şekilde oluşturun:

```sql
CREATE DATABASE Elden COLLATE Turkish_100_CI_AS;
```

```bash
sqlcmd -S . -E -Q "IF DB_ID('Elden') IS NULL CREATE DATABASE Elden COLLATE Turkish_100_CI_AS;"
```

### 2. Şemayı uygula

```bash
dotnet dotnet-ef database update --project src/Elden.Web
```

`dotnet-ef` yerel araç olarak sabitlenmiştir (`.config/dotnet-tools.json`, sürüm 9.0.4) — bu yüzden
`dotnet ef` değil `dotnet dotnet-ef` çağrılır. İlk kez kuruluyorsa: `dotnet tool restore`.

### Yeni migration

```bash
dotnet dotnet-ef migrations add <Ad> --project src/Elden.Web --output-dir Data/Migrations
```

### 3. Başvuru verisini ek ve örnek ilanları aktar

**Bu adım isteğe bağlı değil.** `database update` yalnızca boş tabloları oluşturur; kategoriler
ile il/ilçe listesi bu araçla ekilir. Atlanırsa kategori seçici ve il/ilçe açılır listeleri boş
gelir, ilan verilemez.

```bash
dotnet run --project tools/Elden.DataImport
```

Araç sırayla şunları yapar, hepsi tekrar çalıştırılabilir:

1. **Kategoriler** (`CategorySeeder`) — vasıta/otomobil ve elektronik/telefon dalları.
2. **İl/ilçe** (`LocationSeeder`) — `data/locations/*.json`'dan 81 il, 973 ilçe.
3. **Örnek ilanlar** — `data/*.csv`'den 11.504 ilan (5.428 otomobil, 6.076 telefon).
   Daha önce aktarılanlar (`listing_imports.Source + ExternalId`) atlanır.
4. **Konum düzeltmesi** — aktarılan ilanların il/ilçe metinlerini resmî yazıma çeker
   ("Erzincan/Erzincan" → "Erzincan/Merkez"); yoksa bu ilanlar ilçe süzgecinden düşer.

`data/` altındaki CSV'ler ve `data/locations/*.json` depoda izleniyor, yani klonla birlikte
gelir; ayrıca indirmek gerekmez. Araç dosyaların varlığını şart koşar.

### 4. Öneri modeli (isteğe bağlı)

İlan verme akışındaki "Açıklama öner" / "Fiyat öner" düğmeleri bir dil modeline bağlanır.
Ayarlar `appsettings.json` → `Suggestions`; sağlayıcı `Provider` ile seçilir.

**Ollama (varsayılan, yerel):** modeli bir kez çek, başka ayar gerekmez.

```bash
ollama pull gemma3:12b
```

**Gemini (bulut):** `Provider` değerini `Gemini` yap, anahtarı **user-secrets'a** yaz.
`appsettings.json` depoda izleniyor — anahtar oraya yazılırsa commit'e sızar.

```bash
dotnet user-secrets set "Suggestions:Gemini:ApiKey" "AIza..." --project src/Elden.Web
```

Ortam değişkeni de olur: `Suggestions__Gemini__ApiKey`. Anahtar tanımsızsa ya da modele
ulaşılamazsa öneri üretilmez, ekranda yalnızca hata görünür — uydurma metin yazılmaz.

## Çalıştırma

```bash
dotnet run --project src/Elden.Web
```

Geliştirme ortamında `/tasarim` adresinde tasarım sistemi doğrulama sayfası vardır: bütün
Nocturne bileşen sınıfları, renk rampaları ve 55 Phosphor ikonu tek sayfada. Üretimde 404 döner.

### Ana sayfa (1a) ve satıcı profili (1g)

- `/` — hero + kök kategori kutucukları + "Yakınında" (varsayılan merkeze 5 km) ve
  "Yeni eklenenler" şeritleri (4'er kart). Popüler çipler mevcut katalogla eşleşen aramalardır.
- `/satici/{id}` — kimlik özetinden ad/bio/konum, istatistik şeridi (yayında/satılan/puan/üyelik),
  yayındaki ilan gridi (en çok 24) ve son değerlendirmeler. Satıcı adları artık her yerde
  `AccountService.GetUserSummariesAsync` ile gerçek kullanıcıdan gelir.

### Kendi profilin (/profil)

**İki ayrı profil ekranı var, karıştırma:** `/profil` hesap sahibinin gördüğü, düzenlenebilir
ekran; `/satici/{id}` aynı kişinin herkese açık hâli. Üst çubuktaki kişi ikonu ve mobil tab
bar'daki "Profil" sekmesi `/profil`'e gider; oradaki "Satıcı profilim" düğmesi herkese görünen
hâle geçirir.

| Uç | Ne |
|---|---|
| `GET /profil` | Hesap özeti, hızlı bağlantılar (ilanlarım/favorilerim/mesajlarım), düzenleme formu |
| `POST /profil` | Ad soyadı, tanıtım, il/ilçe kaydeder |

- Yazılabilir alanlar: `DisplayName`, `Bio`, `City`, `District`. **E-posta ve telefon buradan
  değişmez** — ikisi de doğrulama akışı ister, o akış henüz yok (ekranda not olarak yazılı).
- Ad boşsa ya da tanıtım 500 karakteri aşarsa form hata gösterir ve girilen değerler korunur
  (`ProfileEditViewModel`). Ad değişince satıcı profili, ilan kartları ve sohbet başlıkları
  aynı anda güncellenir — hepsi aynı kimlik kaydını okur.
- İl/ilçe süzme 1f'deki desenle aynı: veri sayfaya gömülü, `profile.js` süzer, ek istek yok.
- Anonim kullanıcı `/giris?ReturnUrl=/profil`'e yönlenir; üst çubukta profil ikonu yerine
  "Giriş yap" düğmesi çıkar.

### Mesajlaşma (1h)

| Uç | Ne |
|---|---|
| `GET /mesajlar` | Sohbet listesi; `?f=alis\|satis` süzer, `?ilan={id}` sohbeti kurup oraya yönlenir |
| `GET /mesajlar/{id}` | Açık sohbet; girişte karşı tarafın mesajları okundu sayılır |
| `POST /mesajlar/{id}/gonder` | JS kapalıyken form yedeği — hub'la aynı komutu çalıştırır |
| `/hubs/chat` (SignalR) | `Join` / `Send` / `Typing` / `Read`; grup adı `conv-{id}` |

- SignalR istemcisi self-host: `wwwroot/lib/signalr/signalr.min.js` (8.0.7, unpkg'den indirildi).
- Bağlantı kurulamazsa kompozer klasik POST'a düşer — mesaj yine gider, sayfa yenilenir.
- Aynı ilan + alıcı için tek sohbet açılır; kendi ilanına mesaj atılamaz.
- Hazır yanıt çipleri mesaj kutusunu doldurur; "yazıyor" göstergesi saniyede bir sinyalle,
  "Görüldü" karşı taraf `Read` deyince düşer.

### Mobil alt tab bar (1k)

`_TabBar.cshtml` her `_Layout` sayfasının altında; yalnız <768px'te görünür
(Keşfet / Ara / Favoriler / Mesajlar / Profil). 1f akışı `_DraftLayout`
kullandığından tab bar orada yok — tasarım da akış içinde göstermez.

### Arama ve ilan detayı

| Ekran | Rota |
|---|---|
| Arama (1b) | `/ara?q=&kategori=&min=&max=&durum=&km=&puan=&bireysel=&sirala=&gorunum=&sayfa=` (+ kategoriye özel filtreler, aşağıda) |
| İlan detayı (1d) | `/ilan/{slug}-{id}` |

Bütün filtreler URL'de: sonuç paylaşılabilir ve geri tuşu çalışır. Filtre değişince form
kendiliğinden gönderilir; boş alanlar adrese yazılmaz. `durum` çoklu verilebilir
(`durum=0&durum=1`), `sirala` = 0 en yeni · 1 fiyat artan · 2 fiyat azalan · 3 en yakın.

#### Kategoriye özel filtreler

Kategori seçilince filtre sütununa o dala ait alanlar eklenir (`SearchService.GetFacetsAsync`).
Seçenekler **elle yazılmaz, mevcut ilanlardan türetilir** — marka listesi seçili kategoriye
göre daralır: `elektronik/telefon` 44 marka, `.../iphone` yalnız Apple, `.../android` 43 marka.
Markaların yanında ilan sayısı yazar, çok olan üstte.

| Dal | Ek filtreler | Query |
|---|---|---|
| `elektronik…` | Marka, depolama, batarya sağlığı, 5G | `marka` · `depolama` · `batarya` · `5g` |
| `vasita…` | Marka, model yılı aralığı, kilometre, yakıt, vites, hasar kaydı | `marka` · `yilmin` · `yilmax` · `kilometre` · `yakit` · `vites` · `hasarsiz` |

- `marka` normalleştirilmiş anahtar alır (`APPLE`, `BMW`) ve **iki detay tablosunda da** aranır;
  bu yüzden kategori kaldırılsa bile `?marka=BMW` anlamlı sonuç verir.
- `yakit` = 0 benzin · 1 dizel · 2 elektrik · 3 hibrit. `vites` = 0 manuel · 1 otomatik.
  Kilometre ve model yılı üst/alt sınırdır; `kilometre` **aracın km'si**, mesafe filtresi olan
  `km` ile karıştırma.
- Kategori değişince eski marka/alan seçimleri gönderilmeden temizlenir (`app.js`), yoksa
  otomobil markasıyla telefon araması yapılıp sıfır sonuç dönerdi.
- Her filtre kaldırılabilir çip üretir; kategori seçili değilken bile URL'deki filtreler
  çip olarak görünür, böylece gizli süzgeç kalmaz.

`km` mesafe filtresinin merkezi şimdilik sabit (Kadıköy, 40.99/29.027) — kullanıcı konumu
henüz yok. `km=0` "sınır yok" demektir. Slug değişse bile `/ilan/{slug}-{id}` doğru adrese
301 ile yönlenir; kimlik son 36 karakterdir.

Arama metni şimdilik başlıkta `LIKE` ile aranıyor (Full-Text Search kurulu değil, yukarıya bakın).

### İlan verme akışı (1f)

| Adım | Rota |
|---|---|
| 1 — Fotoğraflar | `/ilan-ver` |
| 2 — Detaylar | `/ilan-ver/detaylar` |
| 3 — Fiyat & konum | `/ilan-ver/fiyat` |

Oturum gerektirir. Kullanıcının aynı anda tek taslağı olur (`ListingStatus.Taslak`); akışa her
girişte o taslak açılır. Form her değişiklikte 1,5 sn sonra sessizce kaydedilir.

**Her adım kendi ucuna kaydeder:** detaylar `POST /ilan-ver/taslak`, fiyat/konum
`POST /ilan-ver/taslak/fiyat`. Kaydediciler yamalı çalışır — **gönderilmeyen alan (null)
değiştirilmez, boş dize ise kullanıcının sildiği anlamına gelir.** Bu kural olmadan 3. adımdaki
otomatik kayıt, 2. adımda yazılan başlık ve açıklamayı siliyordu.

İl ve ilçe açılır listedir; kaynağı mevcut ilanlardaki farklı değerler (81 il, 521 il/ilçe çifti).
Serbest metin olduğu sürece "Istanbul"/"İstanbul" gibi ikizler oluşuyordu. İlçe listesi seçilen
ile göre süzülür, veri sayfaya gömülüdür — ek istek yok. Resmî tam ilçe listesi (973) bir başvuru
tablosuna alınırsa `DraftService.GetLocationsAsync` oradan okuyacak şekilde değiştirilir.

**Görseller yerel diske yazılır:** `wwwroot/yuklenen/{yıl}/{ay}/{anahtar}-{boyut}.webp`.
Her yükleme dört WebP üretir — 96 / 480 / 1200 ve orijinal ölçü. Kaynak hedeften küçükse
büyütülmez. Klasör `.gitignore`'da. S3 uyumlu depoya geçmek için `ImageStorage` sınıfının gövdesini
değiştirmek yeterli; `SaveAsync`/`GetUrl` imzaları aynı kaldığı sürece çağıran kod değişmez.

Kategoriye özel alanlar `DraftService.CategoryFieldsFor` içinde tanımlı — otomobil 13, telefon 7 alan.
Kategori seçilince sayfa tazelenir, çünkü alanlar sunucuda üretilir.

Fiyat ipucu, aynı kategorideki **yayındaki** ilanların %25–%75 aralığıdır (en az 8 ilan
gerekir). Tasarım "satılmış ilanların medyanı" diyor; kaynak veride satış geçmişi yok, ekrandaki
metin de buna göre yazıldı.

### Favoriler (1i)

| Uç | Ne |
|---|---|
| `GET /favorilerim` | Favori listesi; `?f=` ile süzülür: kök kategori slug'ı ya da `dusenler` |
| `POST /favori/{id}` | Favoriye ekle (`PriceAtSave` = o anki fiyat) |
| `POST /favori/{id}/kaldir` | Favoriden çıkar |

Kalp düğmesi iyimser çalışır: arayüz önce boyar, istek arkadan gider, hata dönerse geri alınır.
İki uç da tekrar çağrılmaya dayanıklıdır. Anonim kullanıcı `/giris?returnUrl=…`'e yollanır.
Belirteç `_Layout` içindeki `@Html.AntiForgeryToken()`'dan okunur, `RequestVerificationToken`
başlığıyla gönderilir.

**Fiyat düşüşü rozeti:** kaydedilen fiyata göre %5+ düşüşte kartta "%X düştü" + üstü çizili eski
fiyat. Satılmış/süresi dolmuş ilan %55 opaklık + örtüyle çizilir; tıklayınca aynı kök kategoride
aramaya gider. Kartlardaki kalplerin dolu çizilmesi için `ViewData["FavoriteIds"]` kullanılır
(arama, ilan detayı ve favoriler denetleyicileri doldurur).

Not: `data-favorited` her zaman `"true"`/`"false"` değeriyle yazılır — Razor, null değerli
`data-*` atribütünü kaldırmak yerine boş basıyor, boş atribüt de CSS/JS'te "işaretli" okunuyordu.

### İlanlarım (1j)

| Uç | Ne |
|---|---|
| `GET /ilanlarim?durum=yayinda\|taslak\|satildi\|suresi-doldu` | Sekmeli liste (varsayılan yayında) |
| `POST /ilanlarim/{id}/satildi` | Satıldı işaretle (`SoldAt`) |
| `POST /ilanlarim/{id}/kaldir` | Yayından kaldır → `SuresiDoldu` (ayrı durum yok) |
| `POST /ilanlarim/{id}/yayinla` | Süresi dolmuşu tekrar yayınla (`ExpiresAt` 60 gün tazelenir) |
| `POST /ilanlarim/{id}/one-cikar` | Öne çıkar (`BumpedAt`; sıralama bunu tercih eder) |

Mesaj sayısı ilanın `Conversations` kayıtlarından sayılır. Aksiyonlar sonrasında kullanıcı
geldiği sekmeye döner (`durum` gizli alanla taşınır), sonuç `TempData["Flash"]` ile gösterilir.

### İlan düzenleme

1f akışının aynısı yayındaki (ya da süresi dolmuş) ilan üzerinde çalışır:
`/ilan-ver?ilan={id}` · `/ilan-ver/detaylar?ilan={id}` · `/ilan-ver/fiyat?ilan={id}`.
Formlar kimliği gizli `listingId` alanıyla, fotoğraf uçları `data-photo-grid` üzerindeki
`data-listing-id` ile taşır. Kimlik verilmezse eski davranış: satıcının açık taslağı bulunur.

- Sahiplik her uçta doğrulanır (`DraftService.LoadAsync` satıcı + kimlik süzer).
- Yayındaki ilanda fiyat değişikliği `ChangePrice` ile `PriceHistory`'ye yazılır — favorilerdeki
  düşüş rozeti bu kayda dayanır.
- "Değişiklikleri kaydet" (yayındakinde) `PublishedAt`/`ExpiresAt`'i sıfırlamaz, mükerrer
  `PriceHistory` kaydı düşmez; slug başlıktan tazelenir (eski adres 301 ile yenisine yönlenir).

### Hesap ekranları

| Ekran | Rota |
|---|---|
| Giriş (2a) | `/giris` |
| Kayıt (2b) | `/kayit` |
| Şifre sıfırlama (2c) | `/sifre-sifirla` → `/sifre-sifirla/kod` → `/sifre-sifirla/yeni` |
| Çıkış | `POST /cikis` |

**Şifre sıfırlama kodu geliştirmede gönderilmez, günlüğe yazılır.** Konsolda şu satırı ara:

```bash
[GELİŞTİRME] Şifre sıfırlama kodu (e-posta) → zeynep@ornek.com: 481920
```

Üretimde `VerificationSender` gövdesini gerçek e-posta/SMS sağlayıcısına bağla
(şimdilik yalnızca günlüğe yazıyor). Kod 6 haneli, 10 dakika geçerli, en fazla 5 deneme,
yeniden gönderme 60 saniyede bir. Kodun kendisi saklanmaz — tuzlanmış HMAC-SHA256 özeti tutulur.

Google/Apple düğmeleri tasarımdaki yerinde duruyor. Google `appsettings.json` içindeki
`Authentication:Google:ClientId` doldurulunca çalışır; Apple sağlayıcısı henüz eklenmedi —
yapılandırılmamış sağlayıcıya basınca kullanıcı "henüz açık değil" bilgisini görür.

## Sürekli tümleştirme

`.github/workflows/ci.yml` her push ve pull request'te derler ve testleri koşar. İş akışı bir
SQL Server servis kabı başlatır ve `ELDEN_TEST_DB` ile bağlar, böylece servis testleri de koşar.

## Testler

```bash
dotnet test
```

Testler iki gruba ayrılır:

- **Birim testleri** (model ve yardımcılar) her zaman koşar, bağımlılığı yok.
- **Servis testleri** gerçek SQL Server ister: EF sorguları, `geography` tipi, filtreli
  benzersiz indeksler ve Türkçe harmanlama bellek içi sağlayıcıda doğrulanamaz.
  Bağlantı `ELDEN_TEST_DB` ortam değişkeninden okunur; **tanımlı değilse bu testler atlanır**
  (`dotnet test` yine yeşil kalır, çıktıda "Skipped" görünür).

```bash
$env:ELDEN_TEST_DB = "Server=.;Database=EldenTest;Trusted_Connection=True;TrustServerCertificate=True"
dotnet test
```

Test veritabanı her koşuda sıfırdan kurulup silinir; üzerinde çalıştığın `Elden`
veritabanına dokunmaz — adının farklı olmasına dikkat et.

## SQL Server'a özgü notlar

- **`sqlcmd` ile elle sorgu atarken `-I` bayrağını kullan.** `geography` sütunu olan tablolarda
  (`listings`, `AspNetUsers`) `QUOTED_IDENTIFIER OFF` ile DELETE/UPDATE çalışmaz.

- **Uzamsal indeks** EF modeliyle ifade edilemez; `InitialCreate` migration'ında ham SQL olarak
  eklenir (`SIX_listings_Location`, `GEOGRAPHY_AUTO_GRID`).
- **SRID:** `geography` sütunu SRID 0 kabul etmez. Nokta üretirken daima `Geo.CreatePoint(boylam, enlem)`
  kullanın — SRID 4326'yı o ayarlar.
- **Guid anahtarlar** `SequentialGuid.Create()` ile üretilir; rastgele Guid kümelenmiş indekste
  sayfa bölünmesine yol açardı.
- **Tam metin arama** bu sunucuda kurulu değil (`SERVERPROPERTY('IsFullTextInstalled') = 0`).
  Arama ekranı (1b) için ya SQL Server kurulumundan Full-Text Search özelliği eklenir ya da
  başlangıçta `LIKE` tabanlı arama kullanılır.

## Kaynak veri hakkında (data/*.csv)

- Yapısal alanlar (City, District, BodyType, Brand …) temiz UTF-8.
- **Başlık ve açıklamalarda** kazıyıcı `ı ş ğ İ` harflerini kaybetmiş, yerlerine `?` yazmış:
  "Muyene yeni. 4 lastik s?f?r." Güvenilir biçimde onarılamaz; olduğu gibi aktarılıyor.
  Gerçek ilan metinleriyle çalışılacaksa yeniden kazımak gerekir.
- Fiyat/km alanlarında uç değerler var (77.777.777 TL, 560.000.000 km) — kaynakta öyle.
- Otomobillerdeki `ConditionScore` bir **boya/hasar bütünlük puanı**; 1.000 = 13 parça orijinal.
  Km'yi hesaba katmaz, bu yüzden ilan durumuna çevrilmez.
- İçe aktarılan ilanların tamamı tek bir sistem satıcısına (`letgo-arsiv`) bağlıdır; kaynakta
  gerçek satıcı kimliği yok. Kazınmış satıcı alanları `listing_imports` tablosunda.
