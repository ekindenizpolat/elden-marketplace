using Elden.Web.Formatting;
using Elden.Web.Models;

namespace Elden.Web.Tests.Formatting;

public class TurkishTests
{
    [Theory]
    [InlineData(FuelType.Benzin, false, "Benzin")]
    [InlineData(FuelType.Benzin, true, "Benzin & LPG")]
    [InlineData(FuelType.Dizel, true, "Dizel")]
    public void Yakit_lpg_durumu_ile_birlikte_yazilir(FuelType fuel, bool hasLpg, string expected)
    {
        Assert.Equal(expected, Turkish.Fuel(fuel, hasLpg));
    }
}
