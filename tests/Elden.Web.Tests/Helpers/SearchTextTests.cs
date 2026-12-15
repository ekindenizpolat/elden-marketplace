using Elden.Web.Helpers;

namespace Elden.Web.Tests.Helpers;

public class SearchTextTests
{
    [Theory]
    [InlineData("İPHONE", "iphone")]
    [InlineData("sıfır ayarında", "sifirayarinda")]
    [InlineData("1.0 TCe", "10tce")]
    public void Turkce_metin_aramaya_uygun_normalize_edilir(string input, string expected)
    {
        Assert.Equal(expected, SearchText.Normalize(input));
    }

    [Fact]
    public void Kucuk_yazim_hatasi_katalogdaki_tek_adaya_duzeltilir()
    {
        var corrected = SearchText.CorrectToken("iphnoe", ["iPhone", "Samsung", "Xiaomi"]);

        Assert.Equal("iPhone", corrected);
    }

    [Fact]
    public void Belirsiz_duzeltme_kullanici_metinini_degistirmez()
    {
        var corrected = SearchText.CorrectToken("cart", ["card", "care"]);

        Assert.Equal("cart", corrected);
    }
}
