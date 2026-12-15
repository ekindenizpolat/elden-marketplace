using Elden.Web.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elden.Web.Data.Configurations;

public class ComputerDetailConfiguration : IEntityTypeConfiguration<ComputerDetail>
{
    public void Configure(EntityTypeBuilder<ComputerDetail> builder)
    {
        builder.ToTable("computer_details");

        builder.HasKey(x => x.ListingId);

        builder.HasOne(x => x.Listing)
            .WithOne(x => x.Computer!)
            .HasForeignKey<ComputerDetail>(x => x.ListingId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(x => x.Brand).HasMaxLength(48).IsRequired();
        builder.Property(x => x.BrandKey).HasMaxLength(48).IsRequired();
        builder.Property(x => x.PartType).HasMaxLength(32);
        builder.Property(x => x.PartTypeLabel).HasMaxLength(64);
        builder.Property(x => x.Connection).HasMaxLength(64);
        builder.Property(x => x.ScreenInches).HasPrecision(4, 1);
        builder.Property(x => x.ConditionScore).HasPrecision(4, 3);

        builder.HasIndex(x => x.BrandKey);
        builder.HasIndex(x => x.RamGb);
        builder.HasIndex(x => x.PartType);
    }
}
