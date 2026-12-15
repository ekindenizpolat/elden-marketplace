using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore.Design;

namespace Elden.Web.Data;

/// <summary>
/// `dotnet ef` komutları için tasarım zamanı fabrikası. Bağlantı dizesi ELDEN_DB
/// ortam değişkeninden okunur; migration üretmek için canlı veritabanı gerekmez.
/// </summary>
public class EldenDbContextFactory : IDesignTimeDbContextFactory<EldenDbContext>
{
    /// <summary>
    /// ELDEN_DB tanımlı değilse uygulamanın kendi bağlantısı kullanılır
    /// (appsettings.json + user-secrets), yani <c>dotnet ef</c> ile uygulama aynı
    /// veritabanına bakar.
    ///
    /// Eskiden burada (localdb) yedeği vardı ve sessizce oraya bağlanıyordu: uygulama
    /// bir veritabanına, <c>dotnet ef</c> başkasına. Sonuç, "migrations list"in her şeyi
    /// "Pending" göstermesi ve uygulanmamış migration'ların fark edilmemesiydi.
    /// </summary>
    private static string ResolveConnectionString()
    {
        if (Environment.GetEnvironmentVariable("ELDEN_DB") is { Length: > 0 } fromEnvironment)
        {
            return fromEnvironment;
        }

        var configuration = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile("appsettings.Development.json", optional: true)
            .AddUserSecrets<EldenDbContextFactory>(optional: true)
            .AddEnvironmentVariables()
            .Build();

        return configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException(
                "Bağlantı dizesi bulunamadı. ELDEN_DB ortam değişkenini ver ya da " +
                "komutu src/Elden.Web klasöründen çalıştır.");
    }

    public EldenDbContext CreateDbContext(string[] args)
    {
        var connectionString = ResolveConnectionString();

        var options = new DbContextOptionsBuilder<EldenDbContext>()
            .UseSqlServer(connectionString, sqlServer => sqlServer.UseNetTopologySuite())
            .Options;

        return new EldenDbContext(options);
    }
}
