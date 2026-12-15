using Elden.Web.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elden.Web.Data.Configurations;

public class BillingProfileConfiguration : IEntityTypeConfiguration<BillingProfile>
{
    public void Configure(EntityTypeBuilder<BillingProfile> builder)
    {
        builder.ToTable("billing_profiles");

        // Kullanıcı başına tek fatura kimliği; ayrı bir Id tutmaya gerek yok.
        builder.HasKey(x => x.UserId);
        builder.Property(x => x.UserId).ValueGeneratedNever();

        // TCKN 11, VKN 10 hane; yalnızca rakam saklanır.
        builder.Property(x => x.TaxNumber).HasMaxLength(11).IsRequired();
        builder.Property(x => x.LegalName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.TaxOffice).HasMaxLength(120);
        builder.Property(x => x.Address).HasMaxLength(500).IsRequired();
        builder.Property(x => x.City).HasMaxLength(64).IsRequired();
        builder.Property(x => x.District).HasMaxLength(64);
    }
}

public class ErpAccountConfiguration : IEntityTypeConfiguration<ErpAccount>
{
    public void Configure(EntityTypeBuilder<ErpAccount> builder)
    {
        builder.ToTable("erp_accounts");

        builder.Property(x => x.TaxNumber).HasMaxLength(11).IsRequired();
        builder.Property(x => x.AccountCode).HasMaxLength(40).IsRequired();
        builder.Property(x => x.LegalName).HasMaxLength(200).IsRequired();

        // Mükerrer cari kartı veritabanı engeller: aynı numaraya ikinci kod açılamaz.
        builder.HasIndex(x => x.TaxNumber).IsUnique();
        builder.HasIndex(x => x.AccountCode).IsUnique();
    }
}

public class ServiceProductConfiguration : IEntityTypeConfiguration<ServiceProduct>
{
    public void Configure(EntityTypeBuilder<ServiceProduct> builder)
    {
        builder.ToTable("service_products");

        builder.Property(x => x.Code).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(120).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(400);

        // Para ve oran: kuruş kaybolmasın diye decimal, kesinlik açıkça verilir.
        builder.Property(x => x.UnitPrice).HasPrecision(18, 2);
        builder.Property(x => x.VatRate).HasPrecision(5, 4);

        builder.HasIndex(x => x.Code).IsUnique();
    }
}

public class CartItemConfiguration : IEntityTypeConfiguration<CartItem>
{
    public void Configure(EntityTypeBuilder<CartItem> builder)
    {
        builder.ToTable("cart_items");

        builder.HasOne(x => x.ServiceProduct)
            .WithMany()
            .HasForeignKey(x => x.ServiceProductId)
            .OnDelete(DeleteBehavior.Cascade);

        // İlan silinirse sepetteki satır da gitsin — olmayan ilana hizmet satılamaz.
        builder.HasOne(x => x.Listing)
            .WithMany()
            .HasForeignKey(x => x.ListingId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(x => x.CategorySlug).HasMaxLength(120);

        // Aynı hizmet aynı ilana iki kez eklenemez. Ek ilan hakkında ListingId boştur;
        // SQL Server'da NULL'lar benzersiz sayılmadığı için aynı kategoriye birden çok
        // hak eklenebilir — istenen de bu (iki ek hak = iki ilan).
        builder.HasIndex(x => new { x.UserId, x.ServiceProductId, x.ListingId }).IsUnique();
    }
}

public class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("orders");

        builder.Property(x => x.TaxNumber).HasMaxLength(11).IsRequired();
        builder.Property(x => x.LegalName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.TaxOffice).HasMaxLength(120);
        builder.Property(x => x.Address).HasMaxLength(500).IsRequired();
        builder.Property(x => x.City).HasMaxLength(64).IsRequired();
        builder.Property(x => x.District).HasMaxLength(64);
        builder.Property(x => x.ErpAccountCode).HasMaxLength(40);

        builder.Property(x => x.PaymentReference).HasMaxLength(64);
        builder.Property(x => x.MaskedCard).HasMaxLength(32);
        builder.Property(x => x.PaymentFailureReason).HasMaxLength(400);

        builder.Property(x => x.Subtotal).HasPrecision(18, 2);
        builder.Property(x => x.VatTotal).HasPrecision(18, 2);
        builder.Property(x => x.Total).HasPrecision(18, 2);

        builder.HasMany(x => x.Lines)
            .WithOne(x => x.Order!)
            .HasForeignKey(x => x.OrderId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(x => x.IdempotencyKey).HasMaxLength(64).IsRequired();

        // Çift tahsilatı veritabanı seviyesinde kapatır: aynı kullanıcı aynı anahtarla
        // ikinci bir sipariş açamaz. Kod kontrolü yarışı kaybedebilir, indeks kaybetmez.
        builder.HasIndex(x => new { x.UserId, x.IdempotencyKey }).IsUnique();

        builder.HasIndex(x => new { x.UserId, x.CreatedAt });

        // ERP'ye gönderilmeyi bekleyen siparişleri bulan sorgu: paket dolu, gönderim boş.
        builder.HasIndex(x => x.ErpSentAt);
    }
}

public class OrderLineConfiguration : IEntityTypeConfiguration<OrderLine>
{
    public void Configure(EntityTypeBuilder<OrderLine> builder)
    {
        builder.ToTable("order_lines");

        builder.Property(x => x.ProductName).HasMaxLength(120).IsRequired();
        builder.Property(x => x.CategorySlug).HasMaxLength(120);

        builder.Property(x => x.UnitPrice).HasPrecision(18, 2);
        builder.Property(x => x.VatRate).HasPrecision(5, 4);
        builder.Property(x => x.VatAmount).HasPrecision(18, 2);
        builder.Property(x => x.LineTotal).HasPrecision(18, 2);

        builder.HasIndex(x => x.ListingId);
    }
}

public class ListingAllowanceConfiguration : IEntityTypeConfiguration<ListingAllowance>
{
    public void Configure(EntityTypeBuilder<ListingAllowance> builder)
    {
        builder.ToTable("listing_allowances");

        // Satın alınan her hak kendi satırı: süresi ayrı biter, sayaçta toplanamaz.
        builder.Property(x => x.CategorySlug).HasMaxLength(120);

        // Kota sorgusu daima "bu kullanıcının bu dalda süresi geçmemiş hakları" biçiminde.
        builder.HasIndex(x => new { x.UserId, x.CategorySlug, x.ExpiresAt });
    }
}
