using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using PortalDB.Services;

namespace PortalDB.Migrations
{
    [DbContext(typeof(PortalDbContext))]
    [Migration("20261223000000_AddAssetBookingTransferGroup")]
    public class AddAssetBookingTransferGroup : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AssetBookingItemTransferGroup", schema: "asset", table: "tblAssetBookingItems",
                type: "nvarchar(20)", maxLength: 20, nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AssetBookingItemTransferGroup", schema: "asset", table: "tblAssetBookingItems");
        }
    }
}
