using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elden.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class CarSeriesCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Series",
                table: "car_details",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Series",
                table: "car_details");
        }
    }
}
