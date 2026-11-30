using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rentalink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class RentalRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "request_id",
                table: "handovers",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "renters",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    licence_key = table.Column<string>(type: "text", nullable: false),
                    full_name = table.Column<string>(type: "text", nullable: false),
                    dob = table.Column<DateOnly>(type: "date", nullable: true),
                    licence_number = table.Column<string>(type: "text", nullable: false),
                    licence_country = table.Column<string>(type: "text", nullable: false),
                    licence_expiry = table.Column<DateOnly>(type: "date", nullable: true),
                    phone = table.Column<string>(type: "text", nullable: false),
                    email = table.Column<string>(type: "text", nullable: false),
                    address = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_renters", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "rental_requests",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    car_id = table.Column<string>(type: "character varying(40)", nullable: false),
                    renter_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    secret = table.Column<string>(type: "text", nullable: false),
                    reference = table.Column<string>(type: "text", nullable: false),
                    intent = table.Column<string>(type: "jsonb", nullable: true),
                    licence_front = table.Column<string>(type: "text", nullable: true),
                    licence_back = table.Column<string>(type: "text", nullable: true),
                    licence = table.Column<string>(type: "jsonb", nullable: true),
                    licence_error = table.Column<string>(type: "jsonb", nullable: true),
                    checks = table.Column<string>(type: "jsonb", nullable: false),
                    days = table.Column<int>(type: "integer", nullable: false),
                    total = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    owner_note = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rental_requests", x => x.id);
                    table.ForeignKey(
                        name: "FK_rental_requests_cars_car_id",
                        column: x => x.car_id,
                        principalTable: "cars",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_rental_requests_renters_renter_id",
                        column: x => x.renter_id,
                        principalTable: "renters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "renter_records",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    renter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    car_id = table.Column<string>(type: "text", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    on_time = table.Column<bool>(type: "boolean", nullable: true),
                    damage = table.Column<string>(type: "text", nullable: true),
                    fuel_ok = table.Column<bool>(type: "boolean", nullable: true),
                    clean_ok = table.Column<bool>(type: "boolean", nullable: true),
                    payment = table.Column<string>(type: "text", nullable: true),
                    fines = table.Column<string>(type: "text", nullable: true),
                    rating = table.Column<int>(type: "integer", nullable: true),
                    note = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_renter_records", x => x.id);
                    table.ForeignKey(
                        name: "FK_renter_records_renters_renter_id",
                        column: x => x.renter_id,
                        principalTable: "renters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_renter_records_users_owner_id",
                        column: x => x.owner_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_rental_requests_car_id_status",
                table: "rental_requests",
                columns: new[] { "car_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_rental_requests_reference",
                table: "rental_requests",
                column: "reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_rental_requests_renter_id",
                table: "rental_requests",
                column: "renter_id");

            migrationBuilder.CreateIndex(
                name: "IX_renter_records_owner_id",
                table: "renter_records",
                column: "owner_id");

            migrationBuilder.CreateIndex(
                name: "IX_renter_records_renter_id",
                table: "renter_records",
                column: "renter_id");

            migrationBuilder.CreateIndex(
                name: "IX_renters_licence_key",
                table: "renters",
                column: "licence_key",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "rental_requests");

            migrationBuilder.DropTable(
                name: "renter_records");

            migrationBuilder.DropTable(
                name: "renters");

            migrationBuilder.DropColumn(
                name: "request_id",
                table: "handovers");
        }
    }
}
