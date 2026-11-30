using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rentalink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class LicenceFiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "licence_back",
                table: "rental_requests");

            migrationBuilder.DropColumn(
                name: "licence_front",
                table: "rental_requests");

            migrationBuilder.AddColumn<string>(
                name: "licence_files",
                table: "rental_requests",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]"); // 已有的申请：没有文件列表
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "licence_files",
                table: "rental_requests");

            migrationBuilder.AddColumn<string>(
                name: "licence_back",
                table: "rental_requests",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "licence_front",
                table: "rental_requests",
                type: "text",
                nullable: true);
        }
    }
}
