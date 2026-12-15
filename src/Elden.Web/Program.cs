using System.Globalization;
using System.Threading.RateLimiting;
using Elden.Web.Data;
using Elden.Web.Helpers;
using Elden.Web.Hubs;
using Elden.Web.Models;
using Elden.Web.Services;
using Elden.Web.Services.Erp;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// Para ve tarih biçimleri tr-TR ("2.450 TL", "1 Ağustos 2026").
var turkish = new CultureInfo("tr-TR");
CultureInfo.DefaultThreadCurrentCulture = turkish;
CultureInfo.DefaultThreadCurrentUICulture = turkish;

// — veritabanı —
var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("ConnectionStrings:Default tanımlı değil.");

builder.Services.AddDbContext<EldenDbContext>(options =>
    options.UseSqlServer(connectionString, sqlServer =>
    {
        // Konum sorguları için geography tipi (NetTopologySuite ↔ SQL Server spatial).
        sqlServer.UseNetTopologySuite();
        sqlServer.EnableRetryOnFailure();
    }));

// — kimlik —
builder.Services.AddIdentityCore<ApplicationUser>(options =>
    {
        // 2b ekranındaki şifre kuralları: ≥8 karakter, rakam ve büyük harf.
        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireLowercase = false;
        options.Password.RequireNonAlphanumeric = false;

        options.User.RequireUniqueEmail = true;
        options.SignIn.RequireConfirmedEmail = false;

        // SMS doğrulama kodu (6 hane) için token sağlayıcısı.
        options.Tokens.ChangePhoneNumberTokenProvider = TokenOptions.DefaultPhoneProvider;
    })
    .AddRoles<ApplicationRole>()
    .AddEntityFrameworkStores<EldenDbContext>()
    .AddSignInManager()
    .AddErrorDescriber<TurkishIdentityErrorDescriber>()
    .AddDefaultTokenProviders();

var authentication = builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme);
authentication.AddIdentityCookies();

// Admin alanı normal kullanıcı oturumundan ayrıdır. Kimlik bilgileri kaynak kodda değil,
// user-secrets veya Admin__Username / Admin__Password ortam değişkenlerinde tutulur.
authentication.AddCookie(AdminAuthentication.Scheme, options =>
{
    options.Cookie.Name = ".Pazarla.Admin";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.LoginPath = "/admin/giris";
    options.AccessDeniedPath = "/admin/giris";
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;
});

builder.Services.Configure<AdminOptions>(builder.Configuration.GetSection(AdminOptions.Section));

// Harici sağlayıcılar yalnızca yapılandırıldıklarında eklenir (2a/2b ekranları).
var google = builder.Configuration.GetSection("Authentication:Google");
if (!string.IsNullOrWhiteSpace(google["ClientId"]))
{
    authentication.AddGoogle(options =>
    {
        options.ClientId = google["ClientId"]!;
        options.ClientSecret = google["ClientSecret"]!;
    });
}

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/giris";
    options.LogoutPath = "/cikis";
    options.AccessDeniedPath = "/giris";
});

builder.Services.AddAuthorization();

// — görsel deposu —
builder.Services.Configure<ImageStorageOptions>(builder.Configuration.GetSection("ImageStorage"));

// Görseller wwwroot/yuklenen altına yazılır; yapılandırmada yol verilmediyse burası.
builder.Services.PostConfigure<ImageStorageOptions>(options =>
{
    if (string.IsNullOrWhiteSpace(options.RootPath))
    {
        options.RootPath = Path.Combine(builder.Environment.WebRootPath, "yuklenen");
    }
});

builder.Services.AddSingleton<ImageStorage>();

// — e-posta —
// Şifre appsettings.json'a yazılmaz; user-secrets ya da ortam değişkeninden gelir.
// Yapılandırma eksikse gönderim yerine günlüğe yazan uygulama devreye girer, böylece
// gizli anahtar kurmadan da kayıt/giriş akışları uçtan uca denenebilir.
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection(EmailOptions.Section));

var emailOptions = builder.Configuration.GetSection(EmailOptions.Section).Get<EmailOptions>() ?? new EmailOptions();

if (emailOptions.IsConfigured)
{
    builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
}
else
{
    builder.Services.AddSingleton<IEmailSender, LoggingEmailSender>();
}

// — iş servisleri: her ekranın kendi servisi, denetleyiciler bunları doğrudan çağırır —
builder.Services.AddScoped<AccountService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<LocationService>();
builder.Services.AddScoped<ListingService>();
builder.Services.AddScoped<SearchService>();
builder.Services.AddScoped<DraftService>();
builder.Services.AddScoped<MyListingService>();
builder.Services.AddScoped<FavoriteService>();
builder.Services.AddScoped<MessageService>();
builder.Services.AddScoped<SellerService>();
builder.Services.AddScoped<VerificationSender>();
builder.Services.AddScoped<SuggestionService>();
builder.Services.AddScoped<AdminService>();
builder.Services.AddScoped<AdminErpService>();
builder.Services.AddScoped<CheckoutService>();

// — denetim: şikayet, destek talebi, hesap askısı —
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<SupportService>();
builder.Services.AddScoped<ModerationService>();
builder.Services.AddScoped<BanGuard>();

// — hizmet satışı —
// Ödeme sağlayıcısı ve ERP ucu henüz seçilmedi; ikisi de cephe arkasında duruyor.
// Gerçek uygulamaları geldiğinde yalnızca aşağıdaki iki satır değişir.
builder.Services.Configure<CommerceOptions>(builder.Configuration.GetSection(CommerceOptions.Section));
builder.Services.Configure<ErpOptions>(builder.Configuration.GetSection(ErpOptions.Section));
builder.Services.AddSingleton<ErpInvoiceBuilder>();
builder.Services.AddScoped<IErpClient, LoggingErpClient>();
builder.Services.AddScoped<ErpAccountResolver>();
builder.Services.AddScoped<ErpQueue>();
builder.Services.AddSingleton<IPaymentGateway, FakePaymentGateway>();

// Süresi dolan ilanları saatte bir yayından düşürür (Hangfire gelene kadar).
builder.Services.AddHostedService<ListingExpiryService>();

// ERP'ye ulaşmamış faturaları 15 dakikada bir yeniden dener — satın alma anındaki
// gönderim başarısız olsa bile fatura kuyrukta kalmasın.
builder.Services.AddHostedService<ErpDispatchService>();

// — öneri modeli (1f) — sağlayıcı ayarla seçilir; çağıran taraf (SuggestionService) değişmez.
// Anahtar appsettings.json'a yazılmaz: user-secrets ya da ortam değişkeni.
builder.Services.Configure<LanguageModelOptions>(
    builder.Configuration.GetSection(LanguageModelOptions.Section));

var languageModel = builder.Configuration
    .GetSection(LanguageModelOptions.Section)
    .Get<LanguageModelOptions>() ?? new LanguageModelOptions();

// Yerel model ilk çağrıda ağırlıkları yüklüyor; kısa zaman aşımı boşuna hata verir.
var languageModelTimeout = TimeSpan.FromSeconds(languageModel.TimeoutSeconds);

if (string.Equals(languageModel.Provider, "Gemini", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddHttpClient<ILanguageModel, GeminiLanguageModel>(http =>
    {
        http.BaseAddress = new Uri(languageModel.Gemini.BaseUrl);
        http.Timeout = languageModelTimeout;
    });
}
else
{
    builder.Services.AddHttpClient<ILanguageModel, OllamaLanguageModel>(http =>
    {
        http.BaseAddress = new Uri(languageModel.Ollama.BaseUrl);
        http.Timeout = languageModelTimeout;
    });
}

// Başvuru verisi (il/ilçe, telefon kataloğu) ayda bir değişir ama her sayfa yükünde
// sorgulanıyordu; bellekte tutulur, süreç ömrü boyunca birkaç sorgu eder.
builder.Services.AddMemoryCache();

// — hız sınırı —
// Öneri uçları bir dil modeline gidiyor: yerel modelde 20-40 sn işgal, bulut sağlayıcıda
// doğrudan fatura. Giriş ve şifre sıfırlama ise deneme yanılmaya açık uçlar.
// Sınır kullanıcı başına (oturumsuzsa IP başına) uygulanır.
builder.Services.AddRateLimiter(limiter =>
{
    limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    limiter.AddPolicy(RateLimitPolicies.Suggestions, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.User.UserId()?.ToString() ?? context.Connection.RemoteIpAddress?.ToString() ?? "bilinmeyen",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(5)
            }));

    // Ödeme: kullanıcı başına dakikada 5. Tahsilat yapan uç, deneme yanılmaya açık olmamalı.
    limiter.AddPolicy(RateLimitPolicies.Payment, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.User.UserId()?.ToString() ?? context.Connection.RemoteIpAddress?.ToString() ?? "bilinmeyen",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1)
            }));

    limiter.AddPolicy(RateLimitPolicies.Authentication, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "bilinmeyen",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 20,
                Window = TimeSpan.FromMinutes(5)
            }));
});

builder.Services.AddControllersWithViews();

// Canlı mesajlaşma (1h) — /hubs/chat.
builder.Services.AddSignalR();

var app = builder.Build();

// Kategori ağacı ve hizmet kataloğu açılışta eklenir. İki seeder da slug/kod üzerinden
// tekrar çalıştırılabilir; böylece yeni kategoriler mevcut veritabanlarına da güvenle gelir.
// Hata yutulur — veritabanı o an erişilemezse uygulama yine ayağa kalksın, hata sayfası
// çalışsın; katalog bir sonraki açılışta ekilir.
// Test süresi açıkken satılan her şey dakikalar içinde biter; bunun sessizce üretime
// gitmesi ödenmiş hizmetleri söndürür — açılışta yüksek sesle söylenir.
if (app.Services.GetRequiredService<IOptions<CommerceOptions>>().Value is { UsesTestDuration: true } commerce)
{
    app.Logger.LogWarning(
        "TEST SÜRESİ AÇIK — satın alınan öne çıkarma ve ek ilan hakkı {Minutes} dakika sürecek. "
        + "Üretimde Commerce:TestDurationMinutes boş bırakılmalı.",
        commerce.TestDurationMinutes);
}

// Aynı gerekçe: benzetim açıkken gönderilmemiş faturalar gönderilmiş görünür.
if (app.Services.GetRequiredService<IOptions<ErpOptions>>().Value.SimulateSuccess)
{
    app.Logger.LogWarning(
        "ERP BENZETİMİ AÇIK — cari ve faturalar gerçekten gönderilmeden 'gönderildi' işaretlenecek. "
        + "Üretimde Erp:SimulateSuccess false olmalı.");
}

using (var scope = app.Services.CreateScope())
{
    try
    {
        var db = scope.ServiceProvider.GetRequiredService<EldenDbContext>();
        await CategorySeeder.SeedAsync(db);
        await ServiceProductSeeder.SeedAsync(db);
    }
    catch (Exception exception)
    {
        app.Logger.LogError(exception, "Kategori veya hizmet kataloğu ekilemedi.");
    }
}

// Geliştirmede istisnalar geliştirici sayfasında kalır (yığın izi olmadan hata ayıklanmaz);
// üretimde kullanıcı tasarım dilindeki hata sayfasını görür.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/hata/500");
    app.UseHsts();
}

// Gövdesiz durum kodları (404, 403 …) için de aynı sayfa — her ortamda. Bunlar olmadan
// NotFound() boş bir sayfa döndürüyordu: kullanıcı ne olduğunu da anlamıyordu, geri
// dönecek bir bağlantı da bulamıyordu.
//
// Yalnızca gövdesi olmayan yanıtlar yakalanır; JSON dönen uçlar (ör. fotoğraf yükleme,
// /konum/ilceler) kendi hata gövdelerini korur.
app.UseStatusCodePagesWithReExecute("/hata/{0}");

app.UseHttpsRedirection();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

// Kimlik doğrulamadan sonra: sınır oturum açmış kullanıcıyı tanıyabilsin.
app.UseRateLimiter();

// Askıya alınmış hesap uygulamanın geri kalanını göremez; gerekçe ve itiraz yolu açık kalır.
// Yetkilendirmeden sonra: kim olduğu bilinmeden askı da sorulamaz.
app.UseMiddleware<BanEnforcementMiddleware>();

app.MapStaticAssets();

app.MapControllerRoute(
        name: "default",
        pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapHub<ChatHub>("/hubs/chat");

app.Run();
