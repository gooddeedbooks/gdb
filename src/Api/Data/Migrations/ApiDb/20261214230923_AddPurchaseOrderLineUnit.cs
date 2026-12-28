using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Api.Data.Migrations.ApiDb
{
    /// <inheritdoc />
    public partial class AddPurchaseOrderLineUnit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MeasurementId",
                table: "PurchaseOrderLine",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrderLine_MeasurementId",
                table: "PurchaseOrderLine",
                column: "MeasurementId");

            migrationBuilder.AddForeignKey(
                name: "FK_PurchaseOrderLine_Measurement_MeasurementId",
                table: "PurchaseOrderLine",
                column: "MeasurementId",
                principalTable: "Measurement",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PurchaseOrderLine_Measurement_MeasurementId",
                table: "PurchaseOrderLine");

            migrationBuilder.DropIndex(
                name: "IX_PurchaseOrderLine_MeasurementId",
                table: "PurchaseOrderLine");

            migrationBuilder.DropColumn(
                name: "MeasurementId",
                table: "PurchaseOrderLine");
        }
    }
}
