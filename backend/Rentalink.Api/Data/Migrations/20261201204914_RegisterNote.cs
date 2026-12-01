using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rentalink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class RegisterNote : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "register_note",
                table: "rental_requests",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "register_note",
                table: "rental_requests");
        }
    }
}
