using Elden.Web.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elden.Web.Data.Configurations;

public class ReportConfiguration : IEntityTypeConfiguration<Report>
{
    public void Configure(EntityTypeBuilder<Report> builder)
    {
        builder.ToTable("reports");

        builder.Property(x => x.Description).HasMaxLength(2000);
        builder.Property(x => x.ListingTitle).HasMaxLength(120);
        builder.Property(x => x.ResolvedBy).HasMaxLength(64);
        builder.Property(x => x.ResolutionNote).HasMaxLength(1000);

        builder.Ignore(x => x.IsOpen);

        // İlan silinse de şikayet kuyrukta kalır: başlığın kopyası kayıtta duruyor.
        builder.HasOne(x => x.Listing)
            .WithMany()
            .HasForeignKey(x => x.ListingId)
            .OnDelete(DeleteBehavior.SetNull);

        // Kuyruk: önce açıklar, içinde en eskisi.
        builder.HasIndex(x => new { x.Status, x.CreatedAt });

        // "Bu kullanıcı hakkında daha önce ne gelmiş?" — karar bu listeye bakmadan verilmez.
        builder.HasIndex(x => x.TargetUserId);
        builder.HasIndex(x => x.ReporterId);

        // Aynı kişi aynı hedefi ikinci kez şikayet etmesin (açık şikayet varken); kural
        // serviste de var ama iki sekmeden aynı anda gönderilirse veritabanı tutar.
        builder.HasIndex(x => new { x.ReporterId, x.ListingId })
            .HasDatabaseName("IX_reports_Reporter_Ilan_Acik")
            .IsUnique()
            .HasFilter("[Status] < 2 AND [ListingId] IS NOT NULL");

        builder.HasIndex(x => new { x.ReporterId, x.TargetUserId })
            .HasDatabaseName("IX_reports_Reporter_Kullanici_Acik")
            .IsUnique()
            .HasFilter("[Status] < 2 AND [ListingId] IS NULL AND [TargetUserId] IS NOT NULL");
    }
}

public class SupportTicketConfiguration : IEntityTypeConfiguration<SupportTicket>
{
    public void Configure(EntityTypeBuilder<SupportTicket> builder)
    {
        builder.ToTable("support_tickets");

        builder.Property(x => x.Subject).HasMaxLength(140).IsRequired();

        builder.Ignore(x => x.Number);

        builder.HasMany(x => x.Messages)
            .WithOne(x => x.Ticket!)
            .HasForeignKey(x => x.TicketId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.UserId, x.LastMessageAt });
        builder.HasIndex(x => new { x.Status, x.LastMessageAt });
    }
}

public class SupportTicketMessageConfiguration : IEntityTypeConfiguration<SupportTicketMessage>
{
    public void Configure(EntityTypeBuilder<SupportTicketMessage> builder)
    {
        builder.ToTable("support_ticket_messages");

        builder.Property(x => x.Body).HasMaxLength(4000).IsRequired();
        builder.Property(x => x.AuthorName).HasMaxLength(64);

        builder.HasIndex(x => new { x.TicketId, x.SentAt });
    }
}

public class UserBanConfiguration : IEntityTypeConfiguration<UserBan>
{
    public void Configure(EntityTypeBuilder<UserBan> builder)
    {
        builder.ToTable("user_bans");

        builder.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        builder.Property(x => x.InternalNote).HasMaxLength(1000);
        builder.Property(x => x.BannedBy).HasMaxLength(64).IsRequired();
        builder.Property(x => x.LiftedBy).HasMaxLength(64);

        builder.Ignore(x => x.IsPermanent);

        // Her istekte "bu kullanıcı askıda mı" sorulur; kaldırılmamış kayıtlar ayrı indekste.
        builder.HasIndex(x => x.UserId)
            .HasDatabaseName("IX_user_bans_UserId_Yururlukte")
            .HasFilter("[LiftedAt] IS NULL");

        builder.HasIndex(x => new { x.UserId, x.BannedAt });
    }
}

public class ModerationActionConfiguration : IEntityTypeConfiguration<ModerationAction>
{
    public void Configure(EntityTypeBuilder<ModerationAction> builder)
    {
        builder.ToTable("moderation_actions");

        builder.Property(x => x.Admin).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Note).HasMaxLength(1000);

        builder.HasIndex(x => x.CreatedAt);
        builder.HasIndex(x => x.UserId);
        builder.HasIndex(x => x.ListingId);
    }
}
