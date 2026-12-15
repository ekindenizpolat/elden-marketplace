using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elden.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class ListingAllowances : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_cart_items_UserId_ServiceProductId_ListingId",
                table: "cart_items");

            migrationBuilder.AlterColumn<Guid>(
                name: "ListingId",
                table: "order_lines",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.AddColumn<string>(
                name: "CategorySlug",
                table: "order_lines",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "ListingId",
                table: "cart_items",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.AddColumn<string>(
                name: "CategorySlug",
                table: "cart_items",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "listing_allowances",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CategorySlug = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    ExtraSlots = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_listing_allowances", x => new { x.UserId, x.CategorySlug });
                });

            migrationBuilder.CreateIndex(
                name: "IX_cart_items_UserId_ServiceProductId_ListingId",
                table: "cart_items",
                columns: new[] { "UserId", "ServiceProductId", "ListingId" },
                unique: true,
                filter: "[ListingId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "listing_allowances");

            migrationBuilder.DropIndex(
                name: "IX_cart_items_UserId_ServiceProductId_ListingId",
                table: "cart_items");

            migrationBuilder.DropColumn(
                name: "CategorySlug",
                table: "order_lines");

            migrationBuilder.DropColumn(
                name: "CategorySlug",
                table: "cart_items");

            migrationBuilder.AlterColumn<Guid>(
                name: "ListingId",
                table: "order_lines",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "ListingId",
                table: "cart_items",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_cart_items_UserId_ServiceProductId_ListingId",
                table: "cart_items",
                columns: new[] { "UserId", "ServiceProductId", "ListingId" },
                unique: true);
        }
    }
}
