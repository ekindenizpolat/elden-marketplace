using Elden.Web.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elden.Web.Data.Configurations;

public class FavoriteConfiguration : IEntityTypeConfiguration<Favorite>
{
    public void Configure(EntityTypeBuilder<Favorite> builder)
    {
        builder.ToTable("favorites");

        builder.HasKey(x => new { x.UserId, x.ListingId });
        builder.Property(x => x.PriceBaseline).HasPrecision(12, 2);

        builder.HasOne(x => x.Listing)
            .WithMany()
            .HasForeignKey(x => x.ListingId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.UserId, x.CreatedAt });
    }
}

public class SavedSearchConfiguration : IEntityTypeConfiguration<SavedSearch>
{
    public void Configure(EntityTypeBuilder<SavedSearch> builder)
    {
        builder.ToTable("saved_searches");

        builder.Property(x => x.Name).HasMaxLength(80).IsRequired();
        builder.Property(x => x.Query).HasMaxLength(200);
        builder.Property(x => x.FiltersJson).HasColumnType("nvarchar(max)").IsRequired();

        builder.HasIndex(x => x.UserId);
    }
}

public class ReviewConfiguration : IEntityTypeConfiguration<Review>
{
    public void Configure(EntityTypeBuilder<Review> builder)
    {
        builder.ToTable("reviews");

        builder.Property(x => x.Body).HasMaxLength(2000);

        builder.HasOne(x => x.Listing)
            .WithMany()
            .HasForeignKey(x => x.ListingId)
            .OnDelete(DeleteBehavior.Cascade);

        // Bir kullanıcı bir ilan için satıcıyı bir kez değerlendirir.
        builder.HasIndex(x => new { x.ListingId, x.AuthorId }).IsUnique();
        builder.HasIndex(x => x.SellerId);
    }
}
