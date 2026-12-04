using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rentalink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class CarSpin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "spin_building",
                table: "cars",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "spin_drag_left_next",
                table: "cars",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "spin_error",
                table: "cars",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "spin_frames",
                table: "cars",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "spin_height",
                table: "cars",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "spin_version",
                table: "cars",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "spin_warnings",
                table: "cars",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<int>(
                name: "spin_width",
                table: "cars",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "spin_building",
                table: "cars");

            migrationBuilder.DropColumn(
                name: "spin_drag_left_next",
                table: "cars");

            migrationBuilder.DropColumn(
                name: "spin_error",
                table: "cars");

            migrationBuilder.DropColumn(
                name: "spin_frames",
                table: "cars");

            migrationBuilder.DropColumn(
                name: "spin_height",
                table: "cars");

            migrationBuilder.DropColumn(
                name: "spin_version",
                table: "cars");

            migrationBuilder.DropColumn(
                name: "spin_warnings",
                table: "cars");

            migrationBuilder.DropColumn(
                name: "spin_width",
                table: "cars");
        }
    }
}
