using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rentalink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ServiceDue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "next_service_date",
                table: "cars",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "next_service_km",
                table: "cars",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "next_service_date",
                table: "cars");

            migrationBuilder.DropColumn(
                name: "next_service_km",
                table: "cars");
        }
    }
}
