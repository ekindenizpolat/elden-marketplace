using Elden.Web.Data;
using Elden.Web.Helpers;
using Elden.Web.Models;
using Elden.Web.ViewModels;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Elden.Web.Services;

/// <summary>
/// Kullanıcının şikayet göndermesi. Kuyruğun yönetim tarafı <see cref="ModerationService"/>'te.
///
/// Şikayet, şikayet edilene <b>hiçbir şey söylemez</b>: kim şikayet etti bilgisi karşı
/// tarafa gitmez, ilana da bir işaret düşmez. Aksi hâlde şikayet bir baskı aracına dönerdi.
/// </summary>
public class ReportService(EldenDbContext db)
{
    public async Task<Result> ReportListingAsync(
        Guid reporterId,
        Guid listingId,
        ReportReason reason,
        string? description,
        CancellationToken cancellationToken = default)
    {
        var listing = await db.Listings
            .AsNoTracking()
            .Where(l => l.Id == listingId && l.Status != ListingStatus.Taslak)
            .Select(l => new { l.Id, l.Title, l.SellerId })
            .FirstOrDefaultAsync(cancellationToken);

        if (listing is null)
        {
            return Result.Failure("İlan bulunamadı.");
        }

        if (listing.SellerId == reporterId)
        {
            return Result.Failure("Kendi ilanını şikayet edemezsin.");
        }

        return await AddAsync(
            new Report
            {
                ReporterId = reporterId,
                TargetType = ReportTargetType.Ilan,
                ListingId = listing.Id,
                ListingTitle = listing.Title,
                TargetUserId = listing.SellerId,
                Reason = reason,
                Description = Trimmed(description)
            },
            "Bu ilanı zaten şikayet ettin, incelemesi sürüyor.",
            cancellationToken);
    }

    public async Task<Result> ReportUserAsync(
        Guid reporterId,
        Guid targetUserId,
        ReportReason reason,
        string? description,
        CancellationToken cancellationToken = default)
    {
        if (targetUserId == reporterId)
        {
            return Result.Failure("Kendini şikayet edemezsin.");
        }

        if (!await db.Users.AnyAsync(u => u.Id == targetUserId, cancellationToken))
        {
            return Result.Failure("Kullanıcı bulunamadı.");
        }

        return await AddAsync(
            new Report
            {
                ReporterId = reporterId,
                TargetType = ReportTargetType.Kullanici,
                TargetUserId = targetUserId,
                Reason = reason,
                Description = Trimmed(description)
            },
            "Bu kullanıcıyı zaten şikayet ettin, incelemesi sürüyor.",
            cancellationToken);
    }

    /// <summary>Kullanıcının gönderdiği şikayetler — profilinde "gönderdiklerim" listesi.</summary>
    public async Task<IReadOnlyList<AdminReportRow>> GetMineAsync(
        Guid reporterId, CancellationToken cancellationToken = default) =>
        await db.Reports
            .AsNoTracking()
            .Where(r => r.ReporterId == reporterId)
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new AdminReportRow(
                r.Id, r.TargetType, r.Reason, r.Status, r.Description, r.CreatedAt,
                r.ResolvedAt, r.ResolvedBy, r.ResolutionNote,
                r.ReporterId, "", r.TargetUserId, null, false,
                r.ListingId, r.ListingTitle, r.Listing == null ? null : r.Listing.Slug,
                r.Listing == null ? null : r.Listing.Status, 0))
            .ToListAsync(cancellationToken);

    /// <summary>
    /// Kaydeder. Aynı hedefe açık ikinci şikayet veritabanındaki filtreli benzersiz indekse
    /// takılır — iki sekmeden aynı anda gönderilen form da tek satır bırakır.
    /// </summary>
    private async Task<Result> AddAsync(
        Report report, string duplicateMessage, CancellationToken cancellationToken)
    {
        db.Reports.Add(report);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            db.Entry(report).State = EntityState.Detached;

            return Result.Failure(duplicateMessage);
        }

        return Result.Success();
    }

    private static string? Trimmed(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
