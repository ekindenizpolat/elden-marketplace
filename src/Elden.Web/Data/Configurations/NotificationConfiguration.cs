using Elden.Web.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elden.Web.Data.Configurations;

public class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("notifications");

        builder.Property(x => x.Title).HasMaxLength(160).IsRequired();
        builder.Property(x => x.Body).HasMaxLength(600);
        builder.Property(x => x.Url).HasMaxLength(256);

        builder.Ignore(x => x.IsRead);

        // İlan silinirse ona bağlı bildirimler de gider — tıklanınca 404'e giden satır
        // bildirim değil, tuzaktır.
        builder.HasOne(x => x.Listing)
            .WithMany()
            .HasForeignKey(x => x.ListingId)
            .OnDelete(DeleteBehavior.Cascade);

        // Liste ve zil rozeti aynı sırayı okur: kullanıcının en yenisi.
        builder.HasIndex(x => new { x.UserId, x.CreatedAt });

        // Rozet sayacı yalnızca okunmamışlara bakar; filtreli indeks tabloyu taramasın.
        builder.HasIndex(x => x.UserId)
            .HasDatabaseName("IX_notifications_UserId_Okunmamis")
            .HasFilter("[ReadAt] IS NULL");
    }
}
