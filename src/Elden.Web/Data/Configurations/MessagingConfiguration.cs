using Elden.Web.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elden.Web.Data.Configurations;

public class ConversationConfiguration : IEntityTypeConfiguration<Conversation>
{
    public void Configure(EntityTypeBuilder<Conversation> builder)
    {
        builder.ToTable("conversations");

        builder.HasOne(x => x.Listing)
            .WithMany()
            .HasForeignKey(x => x.ListingId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.Messages)
            .WithOne(x => x.Conversation!)
            .HasForeignKey(x => x.ConversationId)
            .OnDelete(DeleteBehavior.Cascade);

        // Bir alıcı, bir ilan için tek sohbet açar.
        builder.HasIndex(x => new { x.ListingId, x.BuyerId }).IsUnique();

        // Sohbet listesi (1h) son mesaja göre sıralanır.
        builder.HasIndex(x => new { x.BuyerId, x.LastMessageAt });
        builder.HasIndex(x => new { x.SellerId, x.LastMessageAt });
    }
}

public class MessageConfiguration : IEntityTypeConfiguration<Message>
{
    public void Configure(EntityTypeBuilder<Message> builder)
    {
        builder.ToTable("messages");

        builder.Property(x => x.Body).HasMaxLength(4000).IsRequired();

        builder.HasIndex(x => new { x.ConversationId, x.SentAt });
    }
}
