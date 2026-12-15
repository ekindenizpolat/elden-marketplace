using Elden.Web.Helpers;

namespace Elden.Web.Tests.Helpers;

public class TurkishPhoneTests
{
    [Theory]
    [InlineData("5321112233", "+905321112233")]
    [InlineData("05321112233", "+905321112233")]
    [InlineData("905321112233", "+905321112233")]
    [InlineData("+90 532 111 22 33", "+905321112233")]
    [InlineData("0532 111 22 33", "+905321112233")]
    [InlineData("(0532) 111-22-33", "+905321112233")]
    public void Normalize_YazimBicimlerindenBagimsizAyniSonucuVerir(string input, string expected)
    {
        Assert.Equal(expected, TurkishPhone.Normalize(input));
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("2121112233")]       // sabit hat — 5 ile başlamıyor
    [InlineData("532111223")]        // eksik hane
    [InlineData("53211122334")]      // fazla hane
    [InlineData("zeynep@ornek.com")] // e-posta
    public void Normalize_GecersizGirdideNullDoner(string? input)
    {
        Assert.Null(TurkishPhone.Normalize(input));
        Assert.False(TurkishPhone.IsValid(input));
    }

    [Fact]
    public void Format_OkunurBicimeCevirir()
    {
        Assert.Equal("+90 532 111 22 33", TurkishPhone.Format("+905321112233"));
    }

    [Fact]
    public void Mask_SonDortHaneyiBirakir()
    {
        // 2d kod ekranındaki gösterim: +90 5xx xxx 42 18
        Assert.Equal("+90 5xx xxx 22 33", TurkishPhone.Mask("+905321112233"));
    }
}
