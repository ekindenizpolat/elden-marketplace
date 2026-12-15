using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elden.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class NullableListingCondition : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "Condition",
                table: "listings",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            // Daha önce içe aktarılmış otomobillerde durum, boya/hasar puanından yanlış
            // türetilmişti. Otomobilin durumu araca özel alanlardan okunur; boşaltılır.
            migrationBuilder.Sql(
                """
                UPDATE l
                SET l.Condition = NULL
                FROM listings l
                INNER JOIN car_details cd ON cd.ListingId = l.Id;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "Condition",
                table: "listings",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);
        }
    }
}
