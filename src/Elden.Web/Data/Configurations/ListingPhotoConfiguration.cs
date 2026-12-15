using Elden.Web.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elden.Web.Data.Configurations;

public class ListingPhotoConfiguration : IEntityTypeConfiguration<ListingPhoto>
{
    public void Configure(EntityTypeBuilder<ListingPhoto> builder)
    {
        builder.ToTable("listing_photos");

        builder.Property(x => x.StorageKey).HasMaxLength(256).IsRequired();
        builder.Property(x => x.BlurHash).HasMaxLength(64);
        builder.Property(x => x.AltText).HasMaxLength(200);

        builder.HasIndex(x => new { x.ListingId, x.Order });
    }
}

public class ListingAttributeConfiguration : IEntityTypeConfiguration<ListingAttribute>
{
    public void Configure(EntityTypeBuilder<ListingAttribute> builder)
    {
        builder.ToTable("listing_attributes");

        builder.Property(x => x.Name).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Value).HasMaxLength(256).IsRequired();

        builder.HasIndex(x => new { x.ListingId, x.Order });
    }
}

public class PriceHistoryConfiguration : IEntityTypeConfiguration<PriceHistory>
{
    public void Configure(EntityTypeBuilder<PriceHistory> builder)
    {
        builder.ToTable("price_history");

        builder.Property(x => x.Price).HasPrecision(12, 2);
        builder.HasIndex(x => new { x.ListingId, x.ChangedAt });
    }
}
