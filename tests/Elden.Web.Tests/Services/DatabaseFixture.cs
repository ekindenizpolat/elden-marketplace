using Elden.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Elden.Web.Tests.Services;

/// <summary>
/// Servis testleri gerçek SQL Server'a karşı koşar: EF sorguları, <c>geography</c> tipi,
/// filtreli benzersiz indeksler ve Türkçe harmanlama bellek içi sağlayıcıda doğrulanamaz.
///
/// Bağlantı <c>ELDEN_TEST_DB</c> ortam değişkeninden okunur; tanımsızsa testler atlanır
/// (SQL Server'ı olmayan geliştirici <c>dotnet test</c>'i yine çalıştırabilsin).
/// Her koşuda veritabanı sıfırdan kurulur — üzerinde çalıştığın Elden veritabanına dokunmaz.
/// </summary>
public class DatabaseFixture : IAsyncLifetime
{
    public const string SkipReason =
        "SQL Server yok: ELDEN_TEST_DB tanımlı değil. Bkz. docs/development.md.";

    private readonly string? connectionString = Environment.GetEnvironmentVariable("ELDEN_TEST_DB");

    public bool Available => connectionString is not null;

    public async Task InitializeAsync()
    {
        if (!Available)
        {
            return;
        }

        await using var db = CreateContext();

        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();

        await CategorySeeder.SeedAsync(db);
    }

    public async Task DisposeAsync()
    {
        if (!Available)
        {
            return;
        }

        await using var db = CreateContext();
        await db.Database.EnsureDeletedAsync();
    }

    public EldenDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<EldenDbContext>()
            .UseSqlServer(connectionString, sql => sql.UseNetTopologySuite())
            .Options;

        return new EldenDbContext(options);
    }
}

[CollectionDefinition(Name)]
public class DatabaseCollection : ICollectionFixture<DatabaseFixture>
{
    public const string Name = "veritabanı";
}
