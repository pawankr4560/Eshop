using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddInventorySagaCommandResults : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ResultEventType",
                table: "ProcessedIntegrationEvents",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ResultPayload",
                table: "ProcessedIntegrationEvents",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ResultRoutingKey",
                table: "ProcessedIntegrationEvents",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ResultEventType",
                table: "ProcessedIntegrationEvents");

            migrationBuilder.DropColumn(
                name: "ResultPayload",
                table: "ProcessedIntegrationEvents");

            migrationBuilder.DropColumn(
                name: "ResultRoutingKey",
                table: "ProcessedIntegrationEvents");
        }
    }
}
