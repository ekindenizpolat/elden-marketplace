using Elden.Web.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elden.Web.Data.Configurations;

public class ListingConfiguration : IEntityTypeConfiguration<Listing>
{
    public void Configure(EntityTypeBuilder<Listing> builder)
    {
        builder.ToTable("listings");

        builder.Property(x => x.Title).HasMaxLength(120).IsRequired();
        builder.Property(x => x.Slug).HasMaxLength(140).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(8000).IsRequired();
        builder.Property(x => x.Price).HasPrecision(12, 2);
        builder.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        builder.Property(x => x.City).HasMaxLength(64).IsRequired();
        builder.Property(x => x.District).HasMaxLength(64).IsRequired();
        builder.Property(x => x.ModerationNote).HasMaxLength(1000);

        // geography (SRID 4326) — "5 km çevresi" filtresi Location.Distance(...) ile çalışır.
        builder.Property(x => x.Location).HasColumnType("geography");

        builder.HasOne(x => x.Category)
            .WithMany()
            .HasForeignKey(x => x.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.Photos)
            .WithOne(x => x.Listing!)
            .HasForeignKey(x => x.ListingId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.Attributes)
            .WithOne(x => x.Listing!)
            .HasForeignKey(x => x.ListingId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.PriceHistory)
            .WithOne(x => x.Listing!)
            .HasForeignKey(x => x.ListingId)
            .OnDelete(DeleteBehavior.Cascade);

        // Arama (1b): kategori + durum + sıralama alanları.
        builder.HasIndex(x => new { x.Status, x.CategoryId });
        builder.HasIndex(x => x.SellerId);

        // Konum süzgeci (1a "Yakınında" şeridi ve 1b'nin il/ilçe seçimi) her sayfa yükünde
        // çalışıyor; indekssiz hâlde 33 satır için tüm tablo taranıyordu (1.603 mantıksal
        // okuma → 2). Sütun sırası sorgudaki eşitlik sırasıyla aynı: ilçe seçilmediğinde
        // önek (Status, City) yine kullanılabilir.
        builder.HasIndex(x => new { x.Status, x.City, x.District });

        // Satıcının aynı anda tek açık taslağı olur. Kural kodda da var
        // (GetOrCreateDraftAsync) ama iki istek aynı anda gelirse ikisi de "taslak yok"
        // görüp ikişer taslak açıyordu; filtreli benzersiz indeks bunu veritabanında kapatır.
        builder.HasIndex(x => x.SellerId)
            .HasDatabaseName("IX_listings_SellerId_AcikTaslak")
            .IsUnique()
            .HasFilter("[Status] = 0");
        builder.HasIndex(x => x.BumpedAt);
        builder.HasIndex(x => x.CreatedAt);

        // Location için uzamsal indeks EF ile modellenemez; migration'da ham SQL olarak eklenir
        // (CREATE SPATIAL INDEX ... USING GEOGRAPHY_AUTO_GRID).
    }
}
