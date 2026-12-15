using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elden.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class ListingLocationIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_listings_Status_City_District",
                table: "listings",
                columns: new[] { "Status", "City", "District" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_listings_Status_City_District",
                table: "listings");
        }
    }
}
