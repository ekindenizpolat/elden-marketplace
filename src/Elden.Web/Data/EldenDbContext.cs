using System.Reflection;
using Elden.Web.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Elden.Web.Data;

public class EldenDbContext(DbContextOptions<EldenDbContext> options)
    : IdentityDbContext<ApplicationUser, ApplicationRole, Guid>(options)
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Province> Provinces => Set<Province>();
    public DbSet<District> Districts => Set<District>();
    public DbSet<Listing> Listings => Set<Listing>();
    public DbSet<ListingPhoto> ListingPhotos => Set<ListingPhoto>();
    public DbSet<ListingAttribute> ListingAttributes => Set<ListingAttribute>();
    public DbSet<PriceHistory> PriceHistory => Set<PriceHistory>();
    public DbSet<CarDetail> CarDetails => Set<CarDetail>();
    public DbSet<PhoneDetail> PhoneDetails => Set<PhoneDetail>();
    public DbSet<ComputerDetail> ComputerDetails => Set<ComputerDetail>();
    public DbSet<ListingImport> ListingImports => Set<ListingImport>();
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<Favorite> Favorites => Set<Favorite>();
    public DbSet<SavedSearch> SavedSearches => Set<SavedSearch>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<VerificationCode> VerificationCodes => Set<VerificationCode>();
    public DbSet<Notification> Notifications => Set<Notification>();

    // — denetim (şikayet, destek, askı) —
    public DbSet<Report> Reports => Set<Report>();
    public DbSet<SupportTicket> SupportTickets => Set<SupportTicket>();
    public DbSet<SupportTicketMessage> SupportTicketMessages => Set<SupportTicketMessage>();
    public DbSet<UserBan> UserBans => Set<UserBan>();
    public DbSet<ModerationAction> ModerationActions => Set<ModerationAction>();

    // — hizmet satışı (sepet, sipariş, fatura kimliği) —
    public DbSet<BillingProfile> BillingProfiles => Set<BillingProfile>();
    public DbSet<ServiceProduct> ServiceProducts => Set<ServiceProduct>();
    public DbSet<CartItem> CartItems => Set<CartItem>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderLine> OrderLines => Set<OrderLine>();
    public DbSet<ListingAllowance> ListingAllowances => Set<ListingAllowance>();
    public DbSet<ErpAccount> ErpAccounts => Set<ErpAccount>();

    /// <summary>
    /// Cari kodunun sıra numarasını üreten veritabanı dizisi ("120 01 01 <b>00062</b>").
    /// Kodu biz üretiyoruz; iki eşzamanlı satın alma aynı numarayı almasın diye sayaç
    /// uygulamada değil veritabanında tutulur — <c>NEXT VALUE FOR</c> atomiktir.
    /// </summary>
    public const string AccountNumberSequence = "erp_account_no";

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());

        builder.HasSequence<int>(AccountNumberSequence).StartsAt(1).IncrementsBy(1);

        // Anahtarları uygulama üretir (SequentialGuid). EF'in Guid anahtarlar için
        // varsayılan "veritabanı üretir" kabulü kalırsa, dolu anahtarla gelen yeni bir
        // alt kayıt (örn. taslağa eklenen fotoğraf) mevcut satır sanılıp INSERT yerine
        // UPDATE edilir ve "0 satır etkilendi" hatası alınır.
        foreach (var entityType in builder.Model.GetEntityTypes())
        {
            if (!typeof(Entity).IsAssignableFrom(entityType.ClrType))
            {
                continue;
            }

            var key = entityType.FindPrimaryKey()?
                .Properties.SingleOrDefault(p => p.Name == nameof(Entity.Id));

            if (key is not null)
            {
                key.ValueGenerated = ValueGenerated.Never;
            }
        }
    }
}
