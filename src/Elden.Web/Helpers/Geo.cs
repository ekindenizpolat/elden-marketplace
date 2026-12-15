using NetTopologySuite;
using NetTopologySuite.Geometries;

namespace Elden.Web.Helpers;

/// <summary>
/// Konum noktalarının tek üretim yeri. SQL Server geography tipi SRID 0'ı kabul etmez,
/// bu yüzden noktalar daima WGS84 (4326) ile üretilmelidir.
/// </summary>
public static class Geo
{
    public const int Wgs84 = 4326;

    private static readonly GeometryFactory Factory =
        NtsGeometryServices.Instance.CreateGeometryFactory(Wgs84);

    /// <summary>Boylam/enlem sırasına dikkat: X = boylam, Y = enlem.</summary>
    public static Point CreatePoint(double longitude, double latitude) =>
        Factory.CreatePoint(new Coordinate(longitude, latitude));
}
