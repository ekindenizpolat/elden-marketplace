namespace Elden.Web.ViewModels;

public record SellerReviewDto(string AuthorName, int Rating, string? Body, DateTime CreatedAt);

/// <summary>Satıcı profili (1g).</summary>
public record SellerProfileDto(
    Guid Id,
    string DisplayName,
    string Initials,
    string? AvatarUrl,
    string? Bio,
    string? City,
    string? District,
    DateTime MemberSince,
    DateTime? LastSeenAt,
    decimal? Rating,
    int ReviewCount,
    int ActiveCount,
    int SoldCount,
    IReadOnlyList<ListingCardDto> Listings,
    IReadOnlyList<SellerReviewDto> Reviews);
