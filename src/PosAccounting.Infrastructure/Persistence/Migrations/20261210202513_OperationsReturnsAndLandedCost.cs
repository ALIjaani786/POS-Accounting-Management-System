using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PosAccounting.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OperationsReturnsAndLandedCost : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "CreditedAmount",
                table: "SalesReturns",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ReturnCreditAmount",
                table: "Sales",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ReturnCreditAmount",
                table: "Purchases",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "CreditedAmount",
                table: "PurchaseReturns",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "LandedUnitCost",
                table: "PurchaseItems",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CreditedAmount",
                table: "SalesReturns");

            migrationBuilder.DropColumn(
                name: "ReturnCreditAmount",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "ReturnCreditAmount",
                table: "Purchases");

            migrationBuilder.DropColumn(
                name: "CreditedAmount",
                table: "PurchaseReturns");

            migrationBuilder.DropColumn(
                name: "LandedUnitCost",
                table: "PurchaseItems");
        }
    }
}
