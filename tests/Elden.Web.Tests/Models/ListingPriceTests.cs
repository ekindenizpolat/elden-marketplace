using Elden.Web.Models;

namespace Elden.Web.Tests.Models;

public class ListingPriceTests
{
    private static Listing CreateListing(decimal price) => new()
    {
        Title = "Meşe yemek masası",
        Description = "Az kullanılmış, çizik yok.",
        Slug = "mese-yemek-masasi",
        Price = price,
        City = "İstanbul",
        District = "Kadıköy"
    };

    [Fact]
    public void ChangePrice_YeniFiyatiVeGecmisKaydiniYazar()
    {
        var listing = CreateListing(3_000m);
        var now = new DateTime(2026, 8, 1, 12, 0, 0, DateTimeKind.Utc);

        listing.ChangePrice(2_640m, now);

        Assert.Equal(2_640m, listing.Price);
        Assert.Equal(now, listing.UpdatedAt);
        var entry = Assert.Single(listing.PriceHistory);
        Assert.Equal(2_640m, entry.Price);
        Assert.Equal(now, entry.ChangedAt);
    }

    [Fact]
    public void ChangePrice_AyniFiyattaGecmiseKayitDusmez()
    {
        var listing = CreateListing(3_000m);

        listing.ChangePrice(3_000m, DateTime.UtcNow);

        Assert.Empty(listing.PriceHistory);
        Assert.Null(listing.UpdatedAt);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ChangePrice_SifirVeyaNegatifFiyatiReddeder(decimal price)
    {
        var listing = CreateListing(3_000m);

        Assert.Throws<ArgumentOutOfRangeException>(() => listing.ChangePrice(price, DateTime.UtcNow));
    }
}
