# Elden — yol haritası

Bu dosya sıradaki işleri tutar. Tasarım kaynağı `docs/design/Elden Pazar.dc.html`,
kurallar `CLAUDE.md`, kurulum `docs/development.md`.

## Nerede duruyoruz

| Faz | İş | Durum |
|---|---|---|
| 1 | Çözüm iskeleti, EF Core + SQL Server, Identity | ✅ |
| 2 | Nocturne tasarım sistemi, Inter self-host, Phosphor sprite, `/tasarim` | ✅ |
| 3 | Hesap ekranları — giriş (2a), kayıt (2b), şifre sıfırlama (2c) | ✅ |
| 4 | Arama (1b) ve ilan detayı (1d) | ✅ |
| 5 | İlan verme akışı (1f) | ✅ |
| 5 | Favoriler (1i) ve ilanlarım (1j) + ilan düzenleme | ✅ |
| 6 | Mesajlaşma (1h) — SignalR | ✅ |
| 7 | Ana sayfa (1a), satıcı profili (1g), mobil tab bar (1k) | ✅ |

Veri: letgo'dan aktarılan **11.504 ilan** (5.428 otomobil, 6.076 telefon) + elle açılan birkaç ilan.
Yalnızca **otomobil** ve **telefon** kategorileri modellendi.

### Yayında olan rotalar

`/` (1a) · `/ara` · `/ilan/{slug}-{id}` · `/satici/{id}` · `/profil` · `/giris` · `/kayit` ·
`/cikis` · `/sifre-sifirla[/kod|/yeni]` · `/ilan-ver[/detaylar|/fiyat]` (+ `?ilan={id}` = düzenleme) ·
`/favorilerim` · `POST /favori/{id}[/kaldir]` · `/ilanlarim?durum=…` + satır aksiyonları ·
`/mesajlar[/{id}]` + `/hubs/chat` · `/tasarim` (yalnız geliştirme)

Bütün ana ekranlar yayında; kalan işler aşağıdaki "Bilinen eksikler" listesinde.

---

## Sıradaki iş

Ekran borcu kalmadı; sıradaki en değerli işler:

1. **Harita görünümü (1c)** — harita kütüphanesi kararı gerekiyor (ör. self-host Leaflet + OSM).
2. **Hangfire kurulumu** — ilan süresi dolması, kayıtlı arama uyarıları, öksüz dosya temizliği.
3. **Test kapsamı** — `tests/Elden.Web.Tests` içinde servis testleri (favoriler, mesajlaşma, düzenleme akışı).
4. **Değerlendirme yazma akışı** — 1g'de veriler hazır ama yorum bırakma ekranı yok.

---

## Bilinen eksikler ve kararlar

### Ürün / ekran

- **Harita görünümü (1c)** yok. Liste/harita çift yönlü senkron ve "bu alanda ara" düğmesi.
- **İlan detayı B varyantı (1e)** yapılmadı — A/B denemesi istenirse.
- **1a'daki nav ekstraları** (konum düğmesi, "Kategoriler"/"Nasıl çalışır?" bağlantıları, avatar,
  okunmamış mesaj noktası) yok — ortak `_Nav` kullanılıyor; okunmamış rozeti için sayaç ucu gerekir.
- **1a popüler çipleri** tasarımdaki metinler yerine mevcut katalogla (otomobil + telefon) sonuç
  döndüren aramalardır — diğer kategoriler modellenince tasarımdakine dönülebilir.
- **1g'deki "Takip et" ve "Mesaj at" düğmeleri** yok: takip özelliği modellenmedi; sohbet ilana
  bağlı olduğundan profilden genel mesaj başlatılamıyor. Değerlendirme yazma akışı da yok.
- **Profil fotoğrafı yüklenemiyor.** `ApplicationUser.AvatarKey` alanı duruyor ama yükleme ucu
  yok; her yerde baş harf rozeti çiziliyor. `ImageStorage` hazır, yalnızca uç + form gerekiyor.
- **E-posta/telefon değiştirme yok.** İkisi de doğrulama akışı ister (kod gönderimi); `/profil`
  ekranında bilgi olarak gösteriliyor, düzenlenemiyor. Telefon doğrulama rozeti de hep
  "Doğrulanmadı" — SMS sağlayıcısı bağlanınca gerçek değer okunacak.
- **Bildirimler yalnızca uygulama içinde.** İlan satıldı/tekrar satışa çıktı bilgisi sohbete
  sistem mesajı olarak düşer (`MessageType.Sistem`), fiyat değişimi favorilerde rozetlenir
  (`Favorite.PriceChangedAt`, görülünce silinir). E-posta/push yok — sağlayıcı bağlanınca
  aynı iki noktadan tetiklenir. Ayrı bildirim merkezi (zil, `/bildirimler`) tasarımda yok.
- **1h'de dosya/fotoğraf gönderme yok** (ataş ve kamera düğmeleri). `MessageType.Gorsel` hazır,
  yükleme ucu yazılmadı. Konum kartı mesajı da yok.
- **Mesajlarda "yazıyor" ve "Görüldü"** hub'da çalışıyor; iki ayrı kullanıcıyla uçtan uca
  el testi yapılmadı (tek oturumla doğrulandı).
- **1i'deki "Liste oluştur" düğmesi ve "Aramanı kaydet" kutusu** yapılmadı — ikisi de
  `SavedSearch`/liste özelliğine bağlı, o özellik gelince eklenecek.
- **Öneri modeli yerelde çalışıyor.** 1f'deki "Açıklama öner" ve "Fiyat öner" düğmeleri
  Ollama'daki `gemma3:12b`'ye bağlı (`Suggestions` ayar bölümü). Sağlayıcıyı değiştirmek için
  `ILanguageModel`'in yeni bir uygulaması ve `Program.cs`'te tek kayıt satırı yeter. Model
  kapalıysa öneri üretilmez, ekran yalnızca hatayı söyler. Üretimde barındırılan bir modele
  ya da kuyruğa alınmış çağrıya geçmek gerekir — istek yolunda 20-40 sn sürüyor.
- **1j'deki akıllı ipuçları** ("Az ilgi", "Fiyat yüksek?", fiyat önerisi kutusu) yapılmadı —
  benzer ilan karşılaştırması gerektirir, ayrı iş.
- **"Yayından kaldır" ayrı durum tutmaz:** ilan `SuresiDoldu`'ya çekilir ve "Süresi doldu"
  sekmesinden tekrar yayınlanır. Ayrı "Kaldırıldı" durumu istenirse enum + migration gerekir.

### Veri ve arama

- **Tam metin arama kurulu değil.** SQL Server'da Full-Text Search özelliği yok, arama şu an
  yalnızca **başlıkta `LIKE`**. Açıklamalar aranmıyor. Ya sunucuya FTS eklenecek (Türkçe word
  breaker, LCID 1055) ya da arama Elasticsearch'e taşınacak.
- **Kullanıcı konumu yok.** `?km=` filtresi sabit bir merkezden (Kadıköy 40.99/29.027) ölçüyor.
  Gerçek konum için tarayıcı izni ya da profildeki adres gerekiyor — ara adım olarak
  `provinces` tablosundaki il merkezi koordinatı kullanılabilir.
- **İl/ilçe listesi resmî kaynaktan geliyor.** `data/locations/*.json` (TurkiyeAPI v2, MIT —
  81 il, 973 ilçe) `provinces`/`districts` tablolarına ekiliyor (`LocationSeeder`, içe aktarma
  aracından çalışır); `GetLocationsAsync` oradan okuyor. Aktarılan ilanların konum metinleri
  de resmî yazıma çekildi. Merkezi bölünmüş dört büyükşehirde (Van, Malatya, Denizli,
  Şanlıurfa) hangi ilçe olduğu bilinemediği için **460 ilanın ilçesi boş** — il süzgecinde
  çıkarlar, ilçe süzgecinde çıkmazlar.
- **İl koordinatları kullanılmıyor.** `provinces` tablosunda il merkezi enlem/boylamı var;
  `?km=` filtresi hâlâ sabit Kadıköy merkezinden ölçüyor, seçili ile göre ölçebilir.
- **Kaynak veride bozuk metin:** başlık ve açıklamalarda `ı ş ğ İ` harfleri `?` olmuş
  ("Muyene yeni. 4 lastik s?f?r"). Onarılamaz; gerçek metinlerle çalışılacaksa yeniden kazınmalı.
- **Aktarılan ilanların tamamı tek sistem satıcısına bağlı** (`letgo-arsiv`). Satıcı profili
  ekranı yapılınca bu tuhaf görünecek — ya sentetik satıcılara dağıtılmalı ya da profil ekranı
  bu durumu ele almalı.
- **Diğer kategoriler modellenmedi.** Otomobil ve telefon dışındaki dallar için detay tablosu
  kararı verilmedi; o zamana kadar `ListingAttribute` torbası kullanılacak. Kategoriye özel
  arama filtreleri de (marka, depolama, model yılı …) yalnızca bu iki dalda çalışır —
  yeni dal modellenince `GetSearchFacets` içine bir `SearchFacetKind` eklenir.
- **`PhoneDetail.ModelKey` iki biçimde yazılıyor.** Aktarım tireli üretiyor ("IPHONE-13"),
  ilan verme akışı yazılanı büyütüyor ("IPHONE 13") — bu yüzden karşılaştırmalar `ModelSlug`
  üzerinden yapılıyor. Anahtar üretimi tek yere alınırsa (`Slug.From`) `ModelKey` de kullanılabilir.
- **Telefon alanları katalogdan besleniyor, otomobilinkiler değil.** 1f'de marka, model, renk ve
  depolama açılır listedir; kaynak yayındaki telefon ilanlarının farklı değerleri, her listenin
  sonunda "Diğer" + serbest metin kutusu var. Otomobilde marka/model/kasa/renk hâlâ serbest metin —
  aynı düzen (`Choice` + `PhoneCatalogDto` benzeri bir katalog) oraya da taşınabilir.
- **Model/seri filtresi yok.** Marka seçilince "iPhone 13 / 14 / 15" ya da "Civic / Corolla"
  gibi ikinci kademe daraltma tasarlanmadı; `PhoneDetail.ModelSlug` ve `CarDetail.Model`
  alanları hazır, marka seçimine bağlı ikinci liste gerekiyor.

### Teknik borç

- **Test kapsamı hâlâ dar ama artık servis tarafı da var** (54 test). Gerçek SQL Server'a karşı
  koşan testler: konum düzeltmesi, telefon kataloğu, eşzamanlı taslak kaydı, öneri servisinin
  kırpma/temizleme kuralları, konum doğrulaması. `ELDEN_TEST_DB` yoksa atlanırlar.
  **Kapsanmayan:** arama/filtre (`SearchService`), mesajlaşma, favoriler ve denetleyici katmanı.
- **Silinen ilanın fotoğrafları diskte kalıyor.** `ImageStorage.DeleteAsync` yalnızca taslaktan
  fotoğraf kaldırılınca çağrılıyor; ilan silinince dosyalar öksüz kalıyor. Üretimden önce
  temizlik işi (Hangfire) ya da silme akışında çağrı gerekiyor.
- **Hangfire kurulmadı.** Planlanan işler: kayıtlı arama uyarıları, öksüz dosya temizliği.
  İlan süresi dolması artık barındırılan bir servisle işleniyor (`ListingExpiryService`,
  saatte bir); Hangfire gelince oraya taşınır. Fiyat değişimi bildirimi arka plan işi
  beklemiyor: fiyat kaydedilirken favorilere işaret düşülüyor.
- **Silme akışı yok.** İlan silinemiyor (yalnızca yayından kaldırılıyor), bu yüzden "silinen
  ilanın fotoğrafları diskte kalıyor" sorunu henüz doğmadı — silme ucu yazılırken
  `ImageStorage.DeleteAsync` çağrısı da eklenmeli.
- **Hız sınırı var ama dar.** Öneri uçları (kullanıcı başına 5 dk'da 10) ve giriş/şifre
  sıfırlama (IP başına 5 dk'da 20) sınırlı. Diğer yazma uçlarında sınır yok.
- **Konum bütünlüğü doğrulamayla korunuyor, şema ile değil.** `Listing.City`/`District` hâlâ
  metin; kayıt yolunda resmî listeye karşı doğrulanıyor. `ProvinceId`/`DistrictId` yabancı
  anahtarına geçmek arama/kart/profil katmanlarına dokunur — ayrı bir iş.
- **Apple ile giriş yok.** Düğme tasarım gereği duruyor, basılınca "henüz açık değil" diyor.
  Google, `Authentication:Google:ClientId` doldurulunca çalışır.
- **E-posta/SMS sağlayıcısı yok.** Şifre sıfırlama kodu geliştirmede günlüğe yazılıyor
  (`LoggingVerificationSender`). Üretim için `IVerificationSender`'ın gerçek uygulaması gerekli.
- **Arama sonuçları tam sayfa yenileniyor.** Tasarım kısmi güncelleme öngörüyor (htmx ya da
  benzeri). Şu an filtre değişince form gönderiliyor — URL doğru, ama sayfa komple yenileniyor.
- **ImageSharp lisansı:** Six Labors Split License — yıllık geliri 1 M$ üstündeki kuruluşlar
  ticari lisans almalı. Sorun olursa SkiaSharp'a geçilebilir (`ImageStorage` gövdesi değişir).

### Üretime çıkmadan önce

- Gerçek bağlantı dizesi ve gizli anahtarlar (user-secrets / ortam değişkeni) — şu an
  `appsettings.json` içinde geliştirme değerleri var.
- HTTPS zorunlu, HSTS, güvenlik başlıkları.
- Giriş ve şifre sıfırlama uçlarına hız sınırı (rate limiting).
- Hata sayfaları (404/500) tasarım diliyle; şu an MVC varsayılanı.
- Yapılandırılmış günlükleme ve hata izleme.
- `wwwroot/yuklenen` üretimde uygulama klasöründe durmamalı — kalıcı disk ya da nesne deposu.

---

## Çalışma düzeni

- Her adımda derle ve çalıştır; ekranları tasarım tuvaline **piksel düzeyinde** karşılaştır.
- Yeni renk, font ya da boşluk değeri uydurma — hepsi `var(--*)` token'larından gelir.
- Arayüz metni Türkçe ve "sen" dilinde; kod, sınıf adları ve commit mesajları İngilizce.
- Doğrulama bittikten sonra `docs/development.md`'yi güncelle.
