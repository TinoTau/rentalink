using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rentalink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ContractDownloaded : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "contract_downloaded_at",
                table: "rental_requests",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "contract_downloaded_at",
                table: "rental_requests");
        }
    }
}
