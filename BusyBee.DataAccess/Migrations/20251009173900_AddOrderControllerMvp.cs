using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BusyBee.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderControllerMvp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Orders_Specialists_SpecialistId",
                table: "Orders");

            migrationBuilder.AlterColumn<int>(
                name: "SpecialistId",
                table: "Orders",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddForeignKey(
                name: "FK_Orders_Specialists_SpecialistId",
                table: "Orders",
                column: "SpecialistId",
                principalTable: "Specialists",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Orders_Specialists_SpecialistId",
                table: "Orders");

            migrationBuilder.AlterColumn<int>(
                name: "SpecialistId",
                table: "Orders",
                type: "integer",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Orders_Specialists_SpecialistId",
                table: "Orders",
                column: "SpecialistId",
                principalTable: "Specialists",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
