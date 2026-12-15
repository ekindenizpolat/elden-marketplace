using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Elden.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AdminCommissionPanel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "commission_records",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ListingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SellerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GrossAmount = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: false),
                    RatePercent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    CommissionAmount = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    SaleRecordedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CollectedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CancelledAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_commission_records", x => x.Id);
                    table.ForeignKey(
                        name: "FK_commission_records_listings_ListingId",
                        column: x => x.ListingId,
                        principalTable: "listings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "commission_settings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RatePercent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_commission_settings", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "commission_settings",
                columns: new[] { "Id", "RatePercent", "UpdatedAt" },
                values: new object[] { 1, 5m, new DateTime(2026, 8, 8, 0, 0, 0, 0, DateTimeKind.Utc) });

            // Migration öncesinde satıldı olarak işaretlenmiş ilanlar ilk açılışta panelde kaybolmasın.
            // Satış anında ayrı bir oran tutulmadığı için başlangıç oranı (%5) anlık görüntü olarak alınır.
            migrationBuilder.Sql(
                """
                INSERT INTO [commission_records]
                    ([Id], [ListingId], [SellerId], [GrossAmount], [RatePercent],
                     [CommissionAmount], [Currency], [Status], [SaleRecordedAt], [CollectedAt], [CancelledAt])
                SELECT NEWID(), l.[Id], l.[SellerId], l.[Price], s.[RatePercent],
                       ROUND(l.[Price] * s.[RatePercent] / 100.0, 2), l.[Currency], 0,
                       COALESCE(l.[SoldAt], l.[UpdatedAt], l.[CreatedAt]), NULL, NULL
                FROM [listings] AS l
                CROSS JOIN [commission_settings] AS s
                WHERE l.[Status] = 2
                  AND s.[Id] = 1
                  AND NOT EXISTS (
                      SELECT 1 FROM [commission_records] AS c WHERE c.[ListingId] = l.[Id]);
                """);

            migrationBuilder.CreateIndex(
                name: "IX_commission_records_ListingId_SaleRecordedAt",
                table: "commission_records",
                columns: new[] { "ListingId", "SaleRecordedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_commission_records_SellerId",
                table: "commission_records",
                column: "SellerId");

            migrationBuilder.CreateIndex(
                name: "IX_commission_records_Status_SaleRecordedAt",
                table: "commission_records",
                columns: new[] { "Status", "SaleRecordedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "commission_records");

            migrationBuilder.DropTable(
                name: "commission_settings");
        }
    }
}
