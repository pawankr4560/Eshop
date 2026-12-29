using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RestrictInventoryReservationItemDeletion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_InventoryReservationItems_InventoryReservations_ReservationId",
                table: "InventoryReservationItems");

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryReservationItems_InventoryReservations_ReservationId",
                table: "InventoryReservationItems",
                column: "ReservationId",
                principalTable: "InventoryReservations",
                principalColumn: "ReservationId",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_InventoryReservationItems_InventoryReservations_ReservationId",
                table: "InventoryReservationItems");

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryReservationItems_InventoryReservations_ReservationId",
                table: "InventoryReservationItems",
                column: "ReservationId",
                principalTable: "InventoryReservations",
                principalColumn: "ReservationId",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
