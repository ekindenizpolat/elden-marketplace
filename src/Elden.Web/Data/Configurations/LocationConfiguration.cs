using Elden.Web.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elden.Web.Data.Configurations;

public class ProvinceConfiguration : IEntityTypeConfiguration<Province>
{
    public void Configure(EntityTypeBuilder<Province> builder)
    {
        builder.ToTable("provinces");

        // Kimlik plaka kodu: kaynaktan gelir, veritabanı üretmez.
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.Name).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Slug).HasMaxLength(64).IsRequired();

        builder.HasMany(x => x.Districts)
            .WithOne(x => x.Province!)
            .HasForeignKey(x => x.ProvinceId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.Slug).IsUnique();
    }
}

public class DistrictConfiguration : IEntityTypeConfiguration<District>
{
    public void Configure(EntityTypeBuilder<District> builder)
    {
        builder.ToTable("districts");

        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.Name).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Slug).HasMaxLength(64).IsRequired();

        // İlan kaydındaki "İstanbul/Kadıköy" metnini listeyle eşleştiren sorgu bunu kullanır.
        builder.HasIndex(x => new { x.ProvinceId, x.Name });
    }
}
