using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elden.Web.Data.Migrations
{
    /// <summary>
    /// Ek ilan hakkı süreli hâle geldi. Tablo sayaçtan (kullanıcı + kategori başına tek
    /// satır, <c>ExtraSlots</c>) satın alma başına satıra döner: süreler ayrı bittiği için
    /// tek sayaçta tutulamıyorlar.
    ///
    /// Şema değişikliği yerinde yapılamaz — sayaç satırlarını satırlara açmak gerekiyor —
    /// bu yüzden yeni tablo kurulup veri taşınır ve eskisi düşer. Taşınan haklar göç
    /// anından itibaren tam süre alır: ödenmiş bir hak dağıtımla birlikte sönmesin.
    /// </summary>
    public partial class ListingAllowanceExpiry : Migration
    {
        /// <summary>Hakkın gün sayısı — <c>ListingAllowance.DefaultDays</c> ile aynı.</summary>
        private const int Days = 30;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql($"""
                CREATE TABLE [listing_allowances_new] (
                    [Id] uniqueidentifier NOT NULL CONSTRAINT [PK_listing_allowances_new] PRIMARY KEY,
                    [UserId] uniqueidentifier NOT NULL,
                    [CategorySlug] nvarchar(120) NOT NULL,
                    [GrantedAt] datetime2 NOT NULL,
                    [ExpiresAt] datetime2 NOT NULL
                );

                -- Sayaç satırlara açılır: ExtraSlots = 3 olan satır üç hak demektir.
                WITH expanded AS (
                    SELECT [UserId], [CategorySlug], [UpdatedAt], [ExtraSlots] AS [remaining]
                    FROM [listing_allowances]
                    WHERE [ExtraSlots] > 0
                    UNION ALL
                    SELECT [UserId], [CategorySlug], [UpdatedAt], [remaining] - 1
                    FROM expanded
                    WHERE [remaining] > 1
                )
                INSERT INTO [listing_allowances_new] ([Id], [UserId], [CategorySlug], [GrantedAt], [ExpiresAt])
                SELECT NEWID(), [UserId], [CategorySlug], [UpdatedAt], DATEADD(day, {Days}, SYSUTCDATETIME())
                FROM expanded
                OPTION (MAXRECURSION 0);

                DROP TABLE [listing_allowances];
                EXEC sp_rename N'listing_allowances_new', N'listing_allowances';
                EXEC sp_rename N'PK_listing_allowances_new', N'PK_listing_allowances', N'OBJECT';
                """);

            migrationBuilder.CreateIndex(
                name: "IX_listing_allowances_UserId_CategorySlug_ExpiresAt",
                table: "listing_allowances",
                columns: new[] { "UserId", "CategorySlug", "ExpiresAt" });

            // Katalogdaki hak süresiz kurulmuştu; ekilen satır sonradan güncellenmiyor
            // (tohumlama var olan ürüne dokunmaz), o yüzden süre burada yazılır.
            migrationBuilder.Sql($"""
                UPDATE [service_products]
                SET [DurationDays] = {Days},
                    [Name] = N'Ek ilan hakkı · {Days} gün',
                    [Description] = N'Seçtiğin kategoride bir ilan daha açmanı sağlar. {Days} gün geçerlidir.'
                WHERE [Code] = N'EK-ILAN';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_listing_allowances_UserId_CategorySlug_ExpiresAt",
                table: "listing_allowances");

            // Geri dönüşte süre kavramı yok: süresi geçmemiş haklar sayaca toplanır,
            // geçmişler düşer — eski şema onları zaten ifade edemiyor.
            migrationBuilder.Sql("""
                CREATE TABLE [listing_allowances_old] (
                    [UserId] uniqueidentifier NOT NULL,
                    [CategorySlug] nvarchar(120) NOT NULL,
                    [ExtraSlots] int NOT NULL,
                    [UpdatedAt] datetime2 NOT NULL,
                    CONSTRAINT [PK_listing_allowances_old] PRIMARY KEY ([UserId], [CategorySlug])
                );

                INSERT INTO [listing_allowances_old] ([UserId], [CategorySlug], [ExtraSlots], [UpdatedAt])
                SELECT [UserId], [CategorySlug], COUNT(*), MAX([GrantedAt])
                FROM [listing_allowances]
                WHERE [ExpiresAt] > SYSUTCDATETIME()
                GROUP BY [UserId], [CategorySlug];

                DROP TABLE [listing_allowances];
                EXEC sp_rename N'listing_allowances_old', N'listing_allowances';
                EXEC sp_rename N'PK_listing_allowances_old', N'PK_listing_allowances', N'OBJECT';
                """);

            migrationBuilder.Sql("""
                UPDATE [service_products]
                SET [DurationDays] = 0,
                    [Name] = N'Ek ilan hakkı',
                    [Description] = N'Seçtiğin kategoride bir ilan daha açmanı sağlar. Süresi yoktur.'
                WHERE [Code] = N'EK-ILAN';
                """);
        }
    }
}
