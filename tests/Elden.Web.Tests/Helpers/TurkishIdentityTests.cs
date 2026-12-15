using Elden.Web.Helpers;

namespace Elden.Web.Tests.Helpers;

/// <summary>
/// TCKN/VKN sağlaması. Uzunluk kontrolü yetmiyor: geçersiz numarayla kesilen fatura
/// GİB'de reddedilir ve hata satış anında değil gün sonunda görülür.
/// </summary>
public class TurkishIdentityTests
{
    // Sağlama kuralına uyan, gerçek kimseye ait olmayan üretilmiş numaralar.
    [Theory]
    [InlineData("10000000146")]
    [InlineData("11111111110")]
    public void Gecerli_tckn_kabul_edilir(string value) =>
        Assert.True(TurkishIdentity.IsValidTckn(value));

    [Theory]
    [InlineData("10000000147")]  // son hane bozuk
    [InlineData("10000000246")]  // 10. hane bozuk
    [InlineData("01234567890")]  // sıfırla başlayamaz
    [InlineData("1000000014")]   // 10 hane
    [InlineData("100000001466")] // 12 hane
    public void Gecersiz_tckn_reddedilir(string value) =>
        Assert.False(TurkishIdentity.IsValidTckn(value));

    // Sağlama hanesi bağımsız bir uygulamayla hesaplandı, elle uydurulmadı.
    [Theory]
    [InlineData("4980154404")]
    [InlineData("1234567890")]
    [InlineData("8765432107")]
    public void Gecerli_vkn_kabul_edilir(string value) =>
        Assert.True(TurkishIdentity.IsValidVkn(value));

    [Theory]
    [InlineData("4980154403")]  // son hane bir eksik
    [InlineData("1234567891")]
    [InlineData("8765432100")]
    public void Gecersiz_vkn_reddedilir(string value) =>
        Assert.False(TurkishIdentity.IsValidVkn(value));

    [Fact]
    public void Uzunluga_gore_dogru_kural_secilir()
    {
        Assert.True(TurkishIdentity.IsValid("10000000146"));  // 11 hane → TCKN
        Assert.True(TurkishIdentity.IsValid("4980154404"));   // 10 hane → VKN
        Assert.False(TurkishIdentity.IsValid("123"));
        Assert.False(TurkishIdentity.IsValid(null));
    }

    [Fact]
    public void Bosluk_ve_tire_temizlenir() =>
        Assert.True(TurkishIdentity.IsValid("100 000 001 46"));

    [Fact]
    public void Maske_yalnizca_son_dordu_gosterir() =>
        Assert.Equal("*******0146", TurkishIdentity.Mask("10000000146"));
}
