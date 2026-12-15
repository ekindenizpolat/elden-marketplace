using Elden.Web.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elden.Web.Data.Configurations;

public class PhoneDetailConfiguration : IEntityTypeConfiguration<PhoneDetail>
{
    public void Configure(EntityTypeBuilder<PhoneDetail> builder)
    {
        builder.ToTable("phone_details");

        builder.HasKey(x => x.ListingId);

        builder.HasOne(x => x.Listing)
            .WithOne(x => x.Phone!)
            .HasForeignKey<PhoneDetail>(x => x.ListingId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(x => x.Brand).HasMaxLength(32).IsRequired();
        builder.Property(x => x.BrandKey).HasMaxLength(32).IsRequired();
        builder.Property(x => x.Model).HasMaxLength(48).IsRequired();
        builder.Property(x => x.ModelKey).HasMaxLength(48).IsRequired();
        builder.Property(x => x.ModelSlug).HasMaxLength(48).IsRequired();
        builder.Property(x => x.Color).HasMaxLength(32).IsRequired();

        builder.Property(x => x.ScreenInches).HasPrecision(3, 1);
        builder.Property(x => x.CameraMp).HasPrecision(5, 1);
        builder.Property(x => x.ConditionScore).HasPrecision(4, 3);
        builder.Property(x => x.BatteryScore).HasPrecision(4, 3);

        builder.HasIndex(x => new { x.BrandKey, x.ModelKey });
        builder.HasIndex(x => x.StorageGb);
    }
}

public class ListingImportConfiguration : IEntityTypeConfiguration<ListingImport>
{
    public void Configure(EntityTypeBuilder<ListingImport> builder)
    {
        builder.ToTable("listing_imports");

        builder.HasKey(x => x.ListingId);

        builder.HasOne(x => x.Listing)
            .WithOne(x => x.Import!)
            .HasForeignKey<ListingImport>(x => x.ListingId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(x => x.Source).HasMaxLength(32).IsRequired();
        builder.Property(x => x.ExternalId).HasMaxLength(64).IsRequired();
        builder.Property(x => x.ExternalUrl).HasMaxLength(256).IsRequired();
        builder.Property(x => x.SellerType).HasMaxLength(32);
        builder.Property(x => x.SellerRating).HasPrecision(3, 2);

        // Aynı ilan iki kez aktarılmasın — içe aktarma yeniden çalıştırılabilir.
        builder.HasIndex(x => new { x.Source, x.ExternalId }).IsUnique();
    }
}
