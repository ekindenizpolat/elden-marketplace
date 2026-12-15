using Elden.Web.Helpers;

namespace Elden.Web.Tests.Helpers;

public class SlugTests
{
    [Theory]
    [InlineData("Meşe yemek masası", "mese-yemek-masasi")]
    [InlineData("İstanbul'da sıfır ayarında", "istanbul-da-sifir-ayarinda")]
    [InlineData("Ağrı Dağı çıkışlı ürün", "agri-dagi-cikisli-urun")]
    [InlineData("ÜÇÜNCÜ ÖĞÜN", "ucuncu-ogun")]
    public void From_TurkceKarakterleriDogruCevirir(string input, string expected)
    {
        Assert.Equal(expected, Slug.From(input));
    }

    [Theory]
    [InlineData("  çok   boşluklu   ", "cok-bosluklu")]
    [InlineData("iPhone 13 -- 128 GB!!", "iphone-13-128-gb")]
    [InlineData("///", "ilan")]
    [InlineData("", "ilan")]
    public void From_AyiraclariSadelestirir(string input, string expected)
    {
        Assert.Equal(expected, Slug.From(input));
    }

    [Fact]
    public void From_UzunlugaGoreKirparVeTireIleBitmez()
    {
        var slug = Slug.From("sahibinden temiz kullanılmış meşe yemek masası altı sandalye", maxLength: 20);

        Assert.True(slug.Length <= 20);
        Assert.DoesNotContain("--", slug, StringComparison.Ordinal);
        Assert.False(slug.EndsWith('-'));
    }
}
