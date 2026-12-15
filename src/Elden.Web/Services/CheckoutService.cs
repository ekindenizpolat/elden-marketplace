using Elden.Web.Data;
using Elden.Web.Helpers;
using Elden.Web.Models;
using Elden.Web.Services.Erp;
using Elden.Web.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Elden.Web.Services;

/// <summary>
/// Sepet ve satın alma. Satılan şey <b>pazaryerinin kendi hizmeti</b>dir (ilan öne
/// çıkarma) — ilanın konusu olan araba/telefon değil. Ürünler arası alışveriş hâlâ
/// alıcı ile satıcı arasında, mesajlaşarak yürür.
/// </summary>
public class CheckoutService(
    EldenDbContext db,
    IPaymentGateway payments,
    IErpClient erp,
    ErpInvoiceBuilder invoices,
    ErpAccountResolver accounts,
    NotificationService notifications,
    IOptions<CommerceOptions> commerce,
    ILogger<CheckoutService> logger)
{
    private readonly CommerceOptions _commerce = commerce.Value;

    /// <summary>Satın alınabilir hizmetler — sepete eklerken ve katalogda gösterilir.</summary>
    /// <param name="kind">
    /// Verilirse yalnızca o türdeki hizmetler döner. Ekranlar karışmasın diye ayrıldı:
    /// ek ilan hakkı bir ilana satılamaz, öne çıkarma da kategoriye.
    /// </param>
    public async Task<IReadOnlyList<ServiceProduct>> GetCatalogAsync(
        ServiceKind? kind = null, CancellationToken cancellationToken = default) =>
        await db.ServiceProducts
            .AsNoTracking()
            .Where(p => p.IsActive && (kind == null || p.Kind == kind))
            .OrderBy(p => p.SortOrder)
            .ToListAsync(cancellationToken);

    /// <summary>Hizmet satın alınacak ilan — yalnızca sahibine açılır.</summary>
    public Task<Listing?> GetOwnListingAsync(
        Guid userId, Guid listingId, CancellationToken cancellationToken = default) =>
        db.Listings
            .AsNoTracking()
            .FirstOrDefaultAsync(l => l.Id == listingId && l.SellerId == userId, cancellationToken);

    public async Task<CartDto> GetCartAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var rows = await db.CartItems
            .AsNoTracking()
            .Where(item => item.UserId == userId)
            .OrderBy(item => item.CreatedAt)
            .Select(item => new CartLineDto(
                item.Id,
                item.ServiceProductId,
                item.ServiceProduct!.Name,
                item.ServiceProduct.UnitPrice,
                item.ServiceProduct.VatRate,
                item.ListingId,
                item.Listing == null ? null : item.Listing.Title,
                item.Listing == null ? null : item.Listing.Slug,
                item.CategorySlug))
            .ToListAsync(cancellationToken);

        return new CartDto(rows);
    }

    /// <summary>
    /// Sepete ekler. İlan sahibi olmayan biri kendi olmayan ilana hizmet satın alamaz;
    /// aynı hizmet aynı ilana ikinci kez eklenmez.
    /// </summary>
    public async Task<Result> AddAsync(
        Guid userId, string productCode, Guid listingId, CancellationToken cancellationToken = default)
    {
        var product = await db.ServiceProducts
            .FirstOrDefaultAsync(p => p.Code == productCode && p.IsActive, cancellationToken);

        if (product is null)
        {
            return Result.Failure("Hizmet bulunamadı.");
        }

        // Ek ilan hakkı ilana değil kategoriye yazılır (bkz. AddListingSlotAsync). Buradan
        // eklenirse kategorisi boş kalır ve ödeme sonrası hiçbir hakka dönüşmezdi.
        if (product.Kind == ServiceKind.EkIlanHakki)
        {
            return Result.Failure("Ek ilan hakkı ilana eklenmez; \"Ek ilan hakkı\" sayfasından alınır.");
        }

        var owns = await db.Listings
            .AnyAsync(l => l.Id == listingId && l.SellerId == userId, cancellationToken);

        if (!owns)
        {
            return Result.Failure("Bu ilan sana ait değil.");
        }

        var already = await db.CartItems.AnyAsync(
            item => item.UserId == userId
                    && item.ServiceProductId == product.Id
                    && item.ListingId == listingId,
            cancellationToken);

        if (already)
        {
            return Result.Failure("Bu hizmet zaten sepetinde.");
        }

        db.CartItems.Add(new CartItem
        {
            Id = SequentialGuid.Create(),
            UserId = userId,
            ServiceProductId = product.Id,
            ListingId = listingId
        });

        await db.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    /// <summary>
    /// Ek ilan hakkını sepete ekler. İlana değil kategoriye bağlıdır: hak satın alınırken
    /// ortada henüz ilan yoktur. Aynı kategoriye birden çok hak eklenebilir.
    /// </summary>
    public async Task<Result> AddListingSlotAsync(
        Guid userId, string categorySlug, CancellationToken cancellationToken = default)
    {
        var product = await db.ServiceProducts
            .FirstOrDefaultAsync(p => p.Kind == ServiceKind.EkIlanHakki && p.IsActive, cancellationToken);

        if (product is null)
        {
            return Result.Failure("Ek ilan hakkı şu an satışta değil.");
        }

        var root = RootOf(categorySlug);

        var known = await db.Categories.AnyAsync(c => c.Slug == root, cancellationToken);

        if (!known)
        {
            return Result.Failure("Kategori bulunamadı.");
        }

        db.CartItems.Add(new CartItem
        {
            Id = SequentialGuid.Create(),
            UserId = userId,
            ServiceProductId = product.Id,
            ListingId = null,
            CategorySlug = root
        });

        await db.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    /// <summary>Kök dal: "vasita/otomobil" → "vasita". Kota dal düzeyinde tutulur.</summary>
    public static string RootOf(string categorySlug)
    {
        var cut = categorySlug.IndexOf('/', StringComparison.Ordinal);

        return cut < 0 ? categorySlug : categorySlug[..cut];
    }

    /// <summary>
    /// Bu satıcı bu dalda bir ilan daha yayınlayabilir mi? Ücretsiz kota
    /// (<see cref="ListingAllowance.FreeQuota"/>) süresi <b>geçmemiş</b> haklarla toplanır.
    /// </summary>
    public async Task<QuotaState> CanPublishAsync(
        Guid sellerId, string categorySlug, CancellationToken cancellationToken = default)
    {
        var root = RootOf(categorySlug);
        var now = DateTime.UtcNow;

        // Yayında ya da satılmış ilanlar kotayı kullanır; taslak ve süresi dolmuş saymaz.
        var published = await db.Listings
            .CountAsync(l => l.SellerId == sellerId
                             && l.Category != null
                             && (l.Category.Slug == root || l.Category.Slug.StartsWith(root + "/"))
                             && (l.Status == ListingStatus.Yayinda || l.Status == ListingStatus.Satildi),
                cancellationToken);

        // Süresi dolmuş haklar satırda kalır ama sayılmaz. Bitiş anları da okunur:
        // ekran "ne zaman biteceğini" söylemeden hak satmamalı.
        var active = await db.ListingAllowances
            .Where(a => a.UserId == sellerId && a.CategorySlug == root && a.ExpiresAt > now)
            .Select(a => a.ExpiresAt)
            .ToListAsync(cancellationToken);

        var limit = ListingAllowance.FreeQuota + active.Count;

        return new QuotaState(
            published < limit, published, limit, active.Count == 0 ? null : active.Min());
    }

    /// <summary>
    /// Süresi dolan ek ilan haklarının açtığı fazlalığı kapatır: kotanın üstünde kalan
    /// ilanlar yayından düşürülür ve satıcıya haber verilir. Kaç ilanın düştüğünü döner.
    ///
    /// Hak biterken ilanın yayında kalması eskiden <b>bilerek</b> böyleydi; sonuç, bir
    /// aylık hak alıp süresiz iki ilan yayınlamaktı — ücretli hak bir kereye mahsus
    /// ödemeye dönüşüyordu. Kural artık tek: kotayı aşan ilan yayında kalmaz.
    ///
    /// Hangi ilanın kalacağı rastgele değil: önce ödenmiş öne çıkarması süren ilanlar
    /// (satıcı onlara ayrıca para verdi), sonra en eski yayınlananlar kalır. Düşenler
    /// silinmez, <see cref="ListingStatus.SuresiDoldu"/> olur — satıcı hak alıp
    /// "İlanlarım" ekranından tekrar yayınlayabilir.
    /// </summary>
    public async Task<int> EnforceExpiredAllowancesAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        // Kotayı yalnızca satın alınmış hak yükseltiyor: fazlalık ancak bir hakkı biten
        // satıcıda olabilir. Bütün kullanıcıları taramak yerine o kümeye bakılır.
        var affected = await db.ListingAllowances
            .AsNoTracking()
            .Where(a => a.ExpiresAt <= now)
            .Select(a => new { a.UserId, a.CategorySlug })
            .Distinct()
            .ToListAsync(cancellationToken);

        var total = 0;

        foreach (var group in affected)
        {
            var quota = await CanPublishAsync(group.UserId, group.CategorySlug, cancellationToken);

            // Kota kadar ilan yayında olabilir; "Allowed" bir ilan daha eklenebilir mi
            // sorusunun cevabı, burada sorulan ise fazlalık var mı.
            var excess = quota.Published - quota.Limit;

            if (excess <= 0)
            {
                continue;
            }

            var live = await db.Listings
                .Where(l => l.SellerId == group.UserId
                            && l.Status == ListingStatus.Yayinda
                            && l.Category != null
                            && (l.Category.Slug == group.CategorySlug
                                || l.Category.Slug.StartsWith(group.CategorySlug + "/")))
                .OrderByDescending(l => l.FeaturedUntil != null && l.FeaturedUntil > now)
                .ThenBy(l => l.PublishedAt ?? l.CreatedAt)
                .ToListAsync(cancellationToken);

            // Sıra "kalacaklar" sırası; düşenler listenin sonundan alınır.
            var dropped = live.TakeLast(Math.Min(excess, live.Count)).ToList();

            if (dropped.Count == 0)
            {
                continue;
            }

            foreach (var listing in dropped)
            {
                listing.Status = ListingStatus.SuresiDoldu;
                listing.ExpiresAt = now;
                listing.UpdatedAt = now;
            }

            await db.SaveChangesAsync(cancellationToken);

            total += dropped.Count;

            foreach (var listing in dropped)
            {
                await notifications.PushAsync(
                    group.UserId,
                    NotificationKind.IlanYayindanKalkti,
                    "Ek ilan hakkın bitti, ilanın yayından kalktı",
                    $"“{listing.Title}” yayından kaldırıldı. Yeni bir ek ilan hakkı alıp "
                    + "ilanlarım ekranından tekrar yayınlayabilirsin.",
                    "/ilan-hakki",
                    listing.Id,
                    cancellationToken: cancellationToken);
            }
        }

        return total;
    }

    /// <summary>
    /// Kök kategorilerin her biri için kota özeti — ek hak ekranı bunu gösterir.
    /// Kullanıcı hangi dalda ne kadar hakkı kaldığını görmeden satın alma yapmamalı.
    /// </summary>
    public async Task<IReadOnlyList<CategoryQuotaDto>> GetQuotaOverviewAsync(
        Guid userId, CancellationToken cancellationToken = default)
    {
        // Yalnızca kök dallar: kota dal düzeyinde tutuluyor.
        var roots = await db.Categories
            .AsNoTracking()
            .Where(c => c.ParentId == null && c.IsActive)
            .OrderBy(c => c.SortOrder)
            .Select(c => new { c.Name, c.Slug })
            .ToListAsync(cancellationToken);

        var result = new List<CategoryQuotaDto>();

        foreach (var root in roots)
        {
            var quota = await CanPublishAsync(userId, root.Slug, cancellationToken);

            result.Add(new CategoryQuotaDto(
                root.Name, root.Slug, quota.Published, quota.Limit, quota.Allowed, quota.NextExpiry));
        }

        return result;
    }

    public async Task<Result> RemoveAsync(Guid userId, Guid cartItemId, CancellationToken cancellationToken = default)
    {
        var removed = await db.CartItems
            .Where(item => item.Id == cartItemId && item.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken);

        return removed > 0 ? Result.Success() : Result.Failure("Satır bulunamadı.");
    }

    // — fatura bilgisi —

    public Task<BillingProfile?> GetBillingProfileAsync(Guid userId, CancellationToken cancellationToken = default) =>
        db.BillingProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken);

    /// <summary>
    /// Fatura bilgisini kaydeder. TCKN/VKN sağlaması burada yapılır: geçersiz numarayla
    /// kesilen fatura GİB'de reddedilir, hata gün sonunda ortaya çıkar.
    /// </summary>
    public async Task<Result> SaveBillingProfileAsync(
        Guid userId, BillingFormViewModel form, CancellationToken cancellationToken = default)
    {
        var taxNumber = TurkishIdentity.Normalize(form.TaxNumber);

        if (taxNumber is null || !TurkishIdentity.IsValid(taxNumber))
        {
            return Result.Failure(form.Kind == BillingKind.Kurumsal
                ? "Vergi numarası 10 haneli ve geçerli olmalı."
                : "TC kimlik numarası 11 haneli ve geçerli olmalı.");
        }

        // Bireysel TCKN (11), kurumsal VKN (10) ister; ikisi karışmasın.
        var expectedLength = form.Kind == BillingKind.Kurumsal ? 10 : 11;

        if (taxNumber.Length != expectedLength)
        {
            return Result.Failure(form.Kind == BillingKind.Kurumsal
                ? "Kurumsal fatura için 10 haneli vergi numarası gerekir."
                : "Bireysel fatura için 11 haneli TC kimlik numarası gerekir.");
        }

        // Kurumsal cari kartı ERP'de vergi dairesi olmadan açılmıyor; bireyselde istenmez.
        var taxOffice = string.IsNullOrWhiteSpace(form.TaxOffice) ? null : form.TaxOffice.Trim();

        if (form.Kind == BillingKind.Kurumsal && taxOffice is null)
        {
            return Result.Failure("Kurumsal fatura için vergi dairesi gerekir.");
        }

        var existing = await db.BillingProfiles.FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken);

        if (existing is null)
        {
            db.BillingProfiles.Add(new BillingProfile
            {
                UserId = userId,
                Kind = form.Kind,
                TaxNumber = taxNumber,
                LegalName = form.LegalName.Trim(),
                TaxOffice = taxOffice,
                Address = form.Address.Trim(),
                City = form.City.Trim(),
                District = string.IsNullOrWhiteSpace(form.District) ? null : form.District.Trim()
            });
        }
        else
        {
            existing.Kind = form.Kind;
            existing.TaxNumber = taxNumber;
            existing.LegalName = form.LegalName.Trim();
            existing.TaxOffice = taxOffice;
            existing.Address = form.Address.Trim();
            existing.City = form.City.Trim();
            existing.District = string.IsNullOrWhiteSpace(form.District) ? null : form.District.Trim();
            existing.UpdatedAt = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    // — satın alma —

    /// <summary>
    /// Sepeti siparişe çevirir, ödemeyi alır, hizmetleri uygular ve ERP paketini hazırlar.
    /// Tek işlemde yürür: ödeme onaylandığı hâlde hizmetin uygulanmaması ya da sepetin
    /// boşalmaması diye bir ara durum kalmasın.
    /// </summary>
    public async Task<Result<Order>> PlaceOrderAsync(
        Guid userId,
        PaymentRequest payment,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            return Result<Order>.Failure("Ödeme isteği eksik. Sayfayı yenileyip tekrar dene.");
        }

        // Aynı form ikinci kez gönderildiyse yeniden tahsilat yapılmaz; ilk sipariş döner.
        if (await FindByKeyAsync(userId, idempotencyKey, cancellationToken) is { } already)
        {
            return Result<Order>.Success(already);
        }

        var billing = await db.BillingProfiles.AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken);

        if (billing is null)
        {
            return Result<Order>.Failure("Önce fatura bilgilerini doldurman gerekiyor.");
        }

        var items = await db.CartItems
            .Include(item => item.ServiceProduct)
            .Where(item => item.UserId == userId)
            .ToListAsync(cancellationToken);

        if (items.Count == 0)
        {
            return Result<Order>.Failure("Sepetin boş.");
        }

        var order = new Order
        {
            Id = SequentialGuid.Create(),
            UserId = userId,
            IdempotencyKey = idempotencyKey,
            BillingKind = billing.Kind,
            TaxNumber = billing.TaxNumber,
            LegalName = billing.LegalName,
            TaxOffice = billing.TaxOffice,
            Address = billing.Address,
            City = billing.City,
            District = billing.District
        };

        foreach (var item in items)
        {
            var product = item.ServiceProduct!;

            order.Lines.Add(new OrderLine
            {
                Id = SequentialGuid.Create(),
                OrderId = order.Id,
                ServiceProductId = product.Id,
                ListingId = item.ListingId,
                CategorySlug = item.CategorySlug,
                ProductName = product.Name,
                Kind = product.Kind,
                DurationDays = product.DurationDays,
                UnitPrice = product.UnitPrice,
                VatRate = product.VatRate,
                VatAmount = product.VatAmount,
                LineTotal = product.GrossPrice
            });
        }

        order.Subtotal = order.Lines.Sum(line => line.UnitPrice);
        order.VatTotal = order.Lines.Sum(line => line.VatAmount);
        order.Total = order.Subtotal + order.VatTotal;

        // Ödeme, sipariş kaydedilmeden alınır: reddedilirse yarım sipariş kalmasın.
        var charged = await payments.ChargeAsync(payment with { Amount = order.Total }, cancellationToken);

        if (!charged.Approved)
        {
            return Result<Order>.Failure(charged.FailureReason ?? "Ödeme alınamadı.");
        }

        order.Status = OrderStatus.Odendi;
        order.PaidAt = DateTime.UtcNow;
        order.PaymentReference = charged.Reference;
        order.MaskedCard = charged.MaskedCard;

        // Fatura kimlik bilgisiyle değil hesap koduyla kesiliyor: önce cari çözülür.
        // Kayıt yoksa üretilir ve siparişle aynı işlemde yazılır — kod siparişte donar.
        var account = await accounts.ResolveAsync(order, cancellationToken);
        order.ErpAccountCode = account.AccountCode;

        // Paket siparişle birlikte saklanır; uç bağlı değilse bile fatura kaybolmaz.
        // Veritabanına dokunmaz, işlemin dışında hazırlanır.
        var payload = invoices.Build(order);
        order.ErpPayloadJson = invoices.Serialize(payload);

        // Bağlantı EnableRetryOnFailure ile kurulu; yeniden deneyen strateji elle açılan
        // işleme izin vermiyor (denenecek birimin sınırını bilemiyor). İşlemin tamamı
        // stratejinin içine alınır: hata olursa geri sarılıp bütün olarak tekrarlanır.
        var strategy = db.Database.CreateExecutionStrategy();

        try
        {
            await strategy.ExecuteAsync(async () =>
            {
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

                db.Orders.Add(order);
                db.CartItems.RemoveRange(items);

                await ApplyServicesAsync(order, cancellationToken);

                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            });
        }
        catch (DbUpdateException exception) when (IsDuplicateKey(exception))
        {
            // İki istek aynı anda geçti; benzersiz indeks ikincisini reddetti. Kullanıcıya
            // hata değil, ilk siparişin sonucu gösterilir — para bir kez çekildi.
            db.ChangeTracker.Clear();

            var winner = await FindByKeyAsync(userId, idempotencyKey, cancellationToken);

            logger.LogWarning(
                "Çift ödeme denemesi engellendi — kullanıcı {UserId}, anahtar {Key}", userId, idempotencyKey);

            return winner is null
                ? Result<Order>.Failure("Sipariş oluşturulamadı, tekrar dener misin?")
                : Result<Order>.Success(winner);
        }

        // Gönderim işlemin dışında: ERP ulaşılamazsa ödeme geri alınmaz, paket bekler.
        // Sıra bağlayıcı — cari kartı açılmadan fatura karşılıksız hesap koduna düşer.
        try
        {
            if (await accounts.EnsureSentAsync(account, order, cancellationToken)
                && await erp.SendInvoiceAsync(payload, cancellationToken))
            {
                order.ErpSentAt = DateTime.UtcNow;
            }

            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "ERP faturası gönderilemedi — sipariş {OrderId}", order.Id);
        }

        return Result<Order>.Success(order);
    }

    /// <summary>
    /// Satın alınan hizmeti ilana uygular. Öne çıkarma hem sıralama tarihini tazeler
    /// (<see cref="Listing.BumpedAt"/>) hem de süreli rozet için bitiş tarihi koyar.
    /// </summary>
    private async Task ApplyServicesAsync(Order order, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var listingIds = order.Lines
            .Where(line => line.ListingId != null)
            .Select(line => line.ListingId!.Value)
            .Distinct()
            .ToList();

        var listings = await db.Listings
            .Where(l => listingIds.Contains(l.Id) && l.SellerId == order.UserId)
            .ToListAsync(cancellationToken);

        foreach (var line in order.Lines)
        {
            // Ek ilan hakkı bir ilana değil, kategoriye yazılır.
            if (line.Kind == ServiceKind.EkIlanHakki)
            {
                if (line.CategorySlug is { Length: > 0 } slug)
                {
                    // Her hak kendi satırı; var olanın süresi uzatılmaz. İki hak alan
                    // kullanıcı iki ilan açar, biri diğerinin süresini yemez.
                    var days = line.DurationDays > 0 ? line.DurationDays : ListingAllowance.DefaultDays;

                    db.ListingAllowances.Add(new ListingAllowance
                    {
                        Id = SequentialGuid.Create(),
                        UserId = order.UserId,
                        CategorySlug = slug,
                        GrantedAt = now,
                        ExpiresAt = now + _commerce.Duration(days)
                    });
                }

                continue;
            }

            if (listings.FirstOrDefault(l => l.Id == line.ListingId) is not { } listing)
            {
                continue;
            }

            if (line.Kind == ServiceKind.OneCikarma)
            {
                listing.BumpedAt = now;

                // Süre eklenir: hâlihazırda öne çıkmışsa kalan süreye eklenir, sıfırlanmaz.
                var start = listing.FeaturedUntil > now ? listing.FeaturedUntil.Value : now;
                listing.FeaturedUntil = start + _commerce.Duration(line.DurationDays);
            }
        }
    }

    /// <summary>
    /// Kullanıcının sipariş geçmişi (yeniden eskiye). Satırlar da gelir: kullanıcı ne
    /// aldığını görmeli, yalnızca tutarı değil.
    /// </summary>
    public async Task<IReadOnlyList<Order>> GetOrdersAsync(
        Guid userId, CancellationToken cancellationToken = default) =>
        await db.Orders
            .AsNoTracking()
            .Include(order => order.Lines)
            .Where(order => order.UserId == userId)
            .OrderByDescending(order => order.CreatedAt)
            .ToListAsync(cancellationToken);

    /// <summary>Tekillik anahtarıyla daha önce açılmış sipariş.</summary>
    private Task<Order?> FindByKeyAsync(Guid userId, string key, CancellationToken cancellationToken) =>
        db.Orders
            .AsNoTracking()
            .Include(o => o.Lines)
            .FirstOrDefaultAsync(o => o.UserId == userId && o.IdempotencyKey == key, cancellationToken);

    /// <summary>Benzersiz indeks ihlali mi? SQL Server 2601/2627 kodlarıyla bildirir.</summary>
    private static bool IsDuplicateKey(DbUpdateException exception) =>
        exception.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 };

    public async Task<Order?> GetOrderAsync(
        Guid userId, Guid orderId, CancellationToken cancellationToken = default) =>
        await db.Orders
            .AsNoTracking()
            .Include(o => o.Lines)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.UserId == userId, cancellationToken);
}
