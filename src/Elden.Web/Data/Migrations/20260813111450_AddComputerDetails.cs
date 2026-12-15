using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elden.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddComputerDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "computer_details",
                columns: table => new
                {
                    ListingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Brand = table.Column<string>(type: "nvarchar(48)", maxLength: 48, nullable: false),
                    BrandKey = table.Column<string>(type: "nvarchar(48)", maxLength: 48, nullable: false),
                    RamGb = table.Column<int>(type: "int", nullable: true),
                    ScreenInches = table.Column<decimal>(type: "decimal(4,1)", precision: 4, scale: 1, nullable: true),
                    PartType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    PartTypeLabel = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    Connection = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    CapacityGb = table.Column<int>(type: "int", nullable: true),
                    HasWarranty = table.Column<bool>(type: "bit", nullable: true),
                    ConditionScore = table.Column<decimal>(type: "decimal(4,3)", precision: 4, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_computer_details", x => x.ListingId);
                    table.ForeignKey(
                        name: "FK_computer_details_listings_ListingId",
                        column: x => x.ListingId,
                        principalTable: "listings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_computer_details_BrandKey",
                table: "computer_details",
                column: "BrandKey");

            migrationBuilder.CreateIndex(
                name: "IX_computer_details_PartType",
                table: "computer_details",
                column: "PartType");

            migrationBuilder.CreateIndex(
                name: "IX_computer_details_RamGb",
                table: "computer_details",
                column: "RamGb");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "computer_details");
        }
    }
}
