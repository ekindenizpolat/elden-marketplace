using Elden.Web.Services;

namespace Elden.Web.Tests.Services;

public class AdminServiceTests
{
    [Theory]
    [InlineData(180, 300, 60)]
    [InlineData(100, 300, 33.3)]
    [InlineData(0, 300, 0)]
    public void Pay_toplam_icindeki_orani_verir(decimal part, decimal total, decimal expected)
    {
        Assert.Equal(expected, AdminService.Share(part, total));
    }

    /// <summary>
    /// Hiç satış yokken panel de sıfır göstermeli; oran hesabı sıfıra bölünüp patlamamalı.
    /// </summary>
    [Fact]
    public void Toplam_sifirken_pay_da_sifirdir()
    {
        Assert.Equal(0, AdminService.Share(0, 0));
        Assert.Equal(0, AdminService.Share(150, 0));
    }
}
