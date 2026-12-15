using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elden.Web.Data.Migrations
{
    /// <summary>
    /// İki adımlı giriş zorunlu oldu. Şema değişmiyor; karar zaten girişte veriliyor
    /// (<c>AccountService.SignInAsync</c> kullanıcı bayrağına bakmıyor). Bu göç yalnızca
    /// eski hesaplardaki bayrağı gerçeğe uyduruyor: Identity'nin kendi uçları da
    /// (<c>GetTwoFactorEnabledAsync</c>) aynı yanıtı versin.
    /// </summary>
    public partial class MandatoryTwoFactor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql("UPDATE [AspNetUsers] SET [TwoFactorEnabled] = 1 WHERE [TwoFactorEnabled] = 0;");

        /// <summary>
        /// Geri alınmaz: hangi hesapta bayrağın kapalı olduğu kaydı tutulmuyor ve
        /// hepsini kapatmak, zorunluluktan önce kendi isteğiyle açanların ayarını da silerdi.
        /// </summary>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
