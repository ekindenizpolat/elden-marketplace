using Elden.Web.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elden.Web.Data.Configurations;

public class CarDetailConfiguration : IEntityTypeConfiguration<CarDetail>
{
    public void Configure(EntityTypeBuilder<CarDetail> builder)
    {
        builder.ToTable("car_details");

        builder.HasKey(x => x.ListingId);

        builder.HasOne(x => x.Listing)
            .WithOne(x => x.Car!)
            .HasForeignKey<CarDetail>(x => x.ListingId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(x => x.Brand).HasMaxLength(32).IsRequired();
        builder.Property(x => x.BrandKey).HasMaxLength(32).IsRequired();
        builder.Property(x => x.Model).HasMaxLength(48).IsRequired();
        builder.Property(x => x.Series).HasMaxLength(64);
        builder.Property(x => x.Trim).HasMaxLength(64);
        builder.Property(x => x.BodyType).HasMaxLength(32).IsRequired();
        builder.Property(x => x.Color).HasMaxLength(32).IsRequired();
        builder.Property(x => x.ConditionScore).HasPrecision(4, 3);
        builder.Property(x => x.PanelConditionsJson).HasMaxLength(2000);

        // Arama filtreleri (1b): marka/model, yıl, km.
        builder.HasIndex(x => new { x.BrandKey, x.Model });
        builder.HasIndex(x => x.ModelYear);
        builder.HasIndex(x => x.Km);
        builder.HasIndex(x => x.Fuel);
        builder.HasIndex(x => x.Transmission);
    }
}
