using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rentalink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Walkthrough : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_tour_captures_car_id_slot",
                table: "tour_captures");

            migrationBuilder.DropColumn(
                name: "slot",
                table: "tour_captures");

            migrationBuilder.AddColumn<string>(
                name: "zone",
                table: "tour_captures",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "tour_building",
                table: "cars",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "tour_error",
                table: "cars",
                type: "jsonb",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_tour_captures_car_id",
                table: "tour_captures",
                column: "car_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_tour_captures_car_id",
                table: "tour_captures");

            migrationBuilder.DropColumn(
                name: "zone",
                table: "tour_captures");

            migrationBuilder.DropColumn(
                name: "tour_building",
                table: "cars");

            migrationBuilder.DropColumn(
                name: "tour_error",
                table: "cars");

            migrationBuilder.AddColumn<string>(
                name: "slot",
                table: "tour_captures",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_tour_captures_car_id_slot",
                table: "tour_captures",
                columns: new[] { "car_id", "slot" });
        }
    }
}
