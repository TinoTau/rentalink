using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rentalink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class RenterLicences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "renter_licences",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    renter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    licence_key = table.Column<string>(type: "text", nullable: false),
                    country = table.Column<string>(type: "text", nullable: false),
                    number = table.Column<string>(type: "text", nullable: false),
                    expiry = table.Column<DateOnly>(type: "date", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_renter_licences", x => x.id);
                    table.ForeignKey(
                        name: "FK_renter_licences_renters_renter_id",
                        column: x => x.renter_id,
                        principalTable: "renters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_renters_dob",
                table: "renters",
                column: "dob");

            migrationBuilder.CreateIndex(
                name: "IX_renter_licences_licence_key",
                table: "renter_licences",
                column: "licence_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_renter_licences_renter_id",
                table: "renter_licences",
                column: "renter_id");

            // 已有租户的驾照（renters.licence_key 等）搬到 renter_licences，再删掉旧列
            migrationBuilder.Sql("""
                INSERT INTO renter_licences (id, renter_id, licence_key, country, number, expiry, created_at)
                SELECT gen_random_uuid(), id, licence_key, licence_country, licence_number, licence_expiry, created_at
                FROM renters WHERE licence_key <> '';
                """);

            migrationBuilder.DropIndex(
                name: "IX_renters_licence_key",
                table: "renters");

            migrationBuilder.DropColumn(
                name: "licence_key",
                table: "renters");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "renter_licences");

            migrationBuilder.DropIndex(
                name: "IX_renters_dob",
                table: "renters");

            migrationBuilder.AddColumn<string>(
                name: "licence_key",
                table: "renters",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_renters_licence_key",
                table: "renters",
                column: "licence_key",
                unique: true);
        }
    }
}
