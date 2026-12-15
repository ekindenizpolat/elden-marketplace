using Elden.Web.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elden.Web.Data.Configurations;

public class VerificationCodeConfiguration : IEntityTypeConfiguration<VerificationCode>
{
    public void Configure(EntityTypeBuilder<VerificationCode> builder)
    {
        builder.ToTable("verification_codes");

        builder.Property(x => x.CodeHash).HasMaxLength(32).IsRequired();
        builder.Property(x => x.Salt).HasMaxLength(16).IsRequired();
        builder.Property(x => x.Destination).HasMaxLength(256).IsRequired();

        // "Son 60 saniyede bu amaçla kod istendi mi" sorgusu bu indeksi kullanır.
        builder.HasIndex(x => new { x.UserId, x.Purpose, x.CreatedAt });
    }
}
