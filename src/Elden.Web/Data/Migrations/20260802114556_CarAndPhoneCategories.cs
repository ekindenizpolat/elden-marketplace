using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elden.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class CarAndPhoneCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "car_details",
                columns: table => new
                {
                    ListingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Brand = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    BrandKey = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Model = table.Column<string>(type: "nvarchar(48)", maxLength: 48, nullable: false),
                    Trim = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ModelYear = table.Column<int>(type: "int", nullable: false),
                    Km = table.Column<int>(type: "int", nullable: false),
                    Fuel = table.Column<int>(type: "int", nullable: false),
                    Transmission = table.Column<int>(type: "int", nullable: false),
                    Drivetrain = table.Column<int>(type: "int", nullable: false),
                    Plate = table.Column<int>(type: "int", nullable: false),
                    BodyType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Color = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    HasLpg = table.Column<bool>(type: "bit", nullable: false),
                    HasDamageRecord = table.Column<bool>(type: "bit", nullable: false),
                    HasHeavyDamageRecord = table.Column<bool>(type: "bit", nullable: false),
                    HasLien = table.Column<bool>(type: "bit", nullable: false),
                    HasWarranty = table.Column<bool>(type: "bit", nullable: false),
                    AcceptsTradeIn = table.Column<bool>(type: "bit", nullable: false),
                    ConditionScore = table.Column<decimal>(type: "decimal(4,3)", precision: 4, scale: 3, nullable: false),
                    PanelsDeclared = table.Column<int>(type: "int", nullable: false),
                    PanelsOriginal = table.Column<int>(type: "int", nullable: false),
                    PanelsPainted = table.Column<int>(type: "int", nullable: false),
                    PanelsLocallyPainted = table.Column<int>(type: "int", nullable: false),
                    PanelsReplaced = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_car_details", x => x.ListingId);
                    table.ForeignKey(
                        name: "FK_car_details_listings_ListingId",
                        column: x => x.ListingId,
                        principalTable: "listings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "listing_imports",
                columns: table => new
                {
                    ListingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Source = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ExternalId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ExternalUrl = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    SellerType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    SellerRating = table.Column<decimal>(type: "decimal(3,2)", precision: 3, scale: 2, nullable: true),
                    IsPlusSeller = table.Column<bool>(type: "bit", nullable: false),
                    FavoriteCount = table.Column<int>(type: "int", nullable: false),
                    ImageCount = table.Column<int>(type: "int", nullable: false),
                    HasVideo = table.Column<bool>(type: "bit", nullable: false),
                    ImportedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_listing_imports", x => x.ListingId);
                    table.ForeignKey(
                        name: "FK_listing_imports_listings_ListingId",
                        column: x => x.ListingId,
                        principalTable: "listings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "phone_details",
                columns: table => new
                {
                    ListingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Brand = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    BrandKey = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Model = table.Column<string>(type: "nvarchar(48)", maxLength: 48, nullable: false),
                    ModelKey = table.Column<string>(type: "nvarchar(48)", maxLength: 48, nullable: false),
                    ModelSlug = table.Column<string>(type: "nvarchar(48)", maxLength: 48, nullable: false),
                    Color = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    StorageGb = table.Column<int>(type: "int", nullable: true),
                    ScreenInches = table.Column<decimal>(type: "decimal(3,1)", precision: 3, scale: 1, nullable: true),
                    BatteryMah = table.Column<int>(type: "int", nullable: true),
                    FastChargeW = table.Column<int>(type: "int", nullable: true),
                    CameraMp = table.Column<decimal>(type: "decimal(5,1)", precision: 5, scale: 1, nullable: true),
                    Has5g = table.Column<bool>(type: "bit", nullable: true),
                    HasWirelessCharging = table.Column<bool>(type: "bit", nullable: true),
                    Supports45g = table.Column<bool>(type: "bit", nullable: true),
                    Warranty = table.Column<int>(type: "int", nullable: false),
                    ConditionScore = table.Column<decimal>(type: "decimal(4,3)", precision: 4, scale: 3, nullable: false),
                    BatteryHealth = table.Column<int>(type: "int", nullable: true),
                    BatteryScore = table.Column<decimal>(type: "decimal(4,3)", precision: 4, scale: 3, nullable: true),
                    BatteryPctLow = table.Column<int>(type: "int", nullable: true),
                    BatteryPctHigh = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_phone_details", x => x.ListingId);
                    table.ForeignKey(
                        name: "FK_phone_details_listings_ListingId",
                        column: x => x.ListingId,
                        principalTable: "listings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_car_details_BrandKey_Model",
                table: "car_details",
                columns: new[] { "BrandKey", "Model" });

            migrationBuilder.CreateIndex(
                name: "IX_car_details_Fuel",
                table: "car_details",
                column: "Fuel");

            migrationBuilder.CreateIndex(
                name: "IX_car_details_Km",
                table: "car_details",
                column: "Km");

            migrationBuilder.CreateIndex(
                name: "IX_car_details_ModelYear",
                table: "car_details",
                column: "ModelYear");

            migrationBuilder.CreateIndex(
                name: "IX_car_details_Transmission",
                table: "car_details",
                column: "Transmission");

            migrationBuilder.CreateIndex(
                name: "IX_listing_imports_Source_ExternalId",
                table: "listing_imports",
                columns: new[] { "Source", "ExternalId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_phone_details_BrandKey_ModelKey",
                table: "phone_details",
                columns: new[] { "BrandKey", "ModelKey" });

            migrationBuilder.CreateIndex(
                name: "IX_phone_details_StorageGb",
                table: "phone_details",
                column: "StorageGb");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "car_details");

            migrationBuilder.DropTable(
                name: "listing_imports");

            migrationBuilder.DropTable(
                name: "phone_details");
        }
    }
}
