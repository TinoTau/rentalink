using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rentalink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "users",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    username = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    password_hash = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    full_name = table.Column<string>(type: "text", nullable: false),
                    trading_name = table.Column<string>(type: "text", nullable: false),
                    address = table.Column<string>(type: "text", nullable: false),
                    phone = table.Column<string>(type: "text", nullable: false),
                    email = table.Column<string>(type: "text", nullable: false),
                    tsl_number = table.Column<string>(type: "text", nullable: false),
                    tsl_expiry = table.Column<DateOnly>(type: "date", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_users", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "cars",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    listed = table.Column<bool>(type: "boolean", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    make = table.Column<string>(type: "text", nullable: false),
                    model = table.Column<string>(type: "text", nullable: false),
                    year = table.Column<int>(type: "integer", nullable: true),
                    plate = table.Column<string>(type: "text", nullable: false),
                    type = table.Column<string>(type: "text", nullable: false),
                    seats = table.Column<int>(type: "integer", nullable: false),
                    bags = table.Column<int>(type: "integer", nullable: false),
                    fuel = table.Column<string>(type: "text", nullable: false),
                    transmission = table.Column<string>(type: "text", nullable: false),
                    drive = table.Column<string>(type: "text", nullable: false),
                    color = table.Column<string>(type: "text", nullable: false),
                    color_name = table.Column<string>(type: "text", nullable: false),
                    daily_rate = table.Column<decimal>(type: "numeric", nullable: false),
                    min_days = table.Column<int>(type: "integer", nullable: false),
                    min_age = table.Column<int>(type: "integer", nullable: false),
                    min_licence_years = table.Column<int>(type: "integer", nullable: false),
                    km_included_zh = table.Column<string>(type: "text", nullable: false),
                    km_included_en = table.Column<string>(type: "text", nullable: false),
                    extra_km_rate = table.Column<decimal>(type: "numeric", nullable: false),
                    fuel_rule = table.Column<string>(type: "text", nullable: false),
                    bond = table.Column<decimal>(type: "numeric", nullable: false),
                    free_cancel_days = table.Column<int>(type: "integer", nullable: false),
                    pickups = table.Column<string>(type: "jsonb", nullable: false),
                    returns = table.Column<string>(type: "jsonb", nullable: false),
                    rules = table.Column<string>(type: "jsonb", nullable: false),
                    snow_chains = table.Column<bool>(type: "boolean", nullable: false),
                    roadside = table.Column<string>(type: "text", nullable: false),
                    insurance = table.Column<string>(type: "jsonb", nullable: true),
                    policy_path = table.Column<string>(type: "text", nullable: true),
                    rego_expiry = table.Column<DateOnly>(type: "date", nullable: true),
                    wof_expiry = table.Column<DateOnly>(type: "date", nullable: true),
                    ruc_until_km = table.Column<int>(type: "integer", nullable: true),
                    odometer_km = table.Column<int>(type: "integer", nullable: true),
                    odometer_read_on = table.Column<DateOnly>(type: "date", nullable: true),
                    tyre_pressure = table.Column<string>(type: "text", nullable: false),
                    tour_version = table.Column<int>(type: "integer", nullable: false),
                    tour_nodes = table.Column<string>(type: "jsonb", nullable: false),
                    tour_warnings = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cars", x => x.id);
                    table.ForeignKey(
                        name: "FK_cars_users_owner_id",
                        column: x => x.owner_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "car_documents",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    car_id = table.Column<string>(type: "character varying(40)", nullable: true),
                    kind = table.Column<string>(type: "text", nullable: false),
                    file_path = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    fields = table.Column<string>(type: "jsonb", nullable: false),
                    error = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_car_documents", x => x.id);
                    table.ForeignKey(
                        name: "FK_car_documents_cars_car_id",
                        column: x => x.car_id,
                        principalTable: "cars",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_car_documents_users_owner_id",
                        column: x => x.owner_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "handovers",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    car_id = table.Column<string>(type: "character varying(40)", nullable: false),
                    renter_name = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_handovers", x => x.id);
                    table.ForeignKey(
                        name: "FK_handovers_cars_car_id",
                        column: x => x.car_id,
                        principalTable: "cars",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "tour_captures",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    car_id = table.Column<string>(type: "character varying(40)", nullable: false),
                    slot = table.Column<string>(type: "text", nullable: false),
                    file_name = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    stage = table.Column<string>(type: "text", nullable: true),
                    verdict = table.Column<string>(type: "text", nullable: true),
                    problems = table.Column<string>(type: "jsonb", nullable: false),
                    captured_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    chosen = table.Column<string>(type: "jsonb", nullable: true),
                    error = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tour_captures", x => x.id);
                    table.ForeignKey(
                        name: "FK_tour_captures_cars_car_id",
                        column: x => x.car_id,
                        principalTable: "cars",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "car_photos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    car_id = table.Column<string>(type: "character varying(40)", nullable: false),
                    handover_id = table.Column<Guid>(type: "uuid", nullable: true),
                    stage = table.Column<string>(type: "text", nullable: false),
                    angle = table.Column<string>(type: "text", nullable: false),
                    file_path = table.Column<string>(type: "text", nullable: false),
                    verdict = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: true),
                    readings = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_car_photos", x => x.id);
                    table.ForeignKey(
                        name: "FK_car_photos_cars_car_id",
                        column: x => x.car_id,
                        principalTable: "cars",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_car_photos_handovers_handover_id",
                        column: x => x.handover_id,
                        principalTable: "handovers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_car_documents_car_id",
                table: "car_documents",
                column: "car_id");

            migrationBuilder.CreateIndex(
                name: "IX_car_documents_owner_id_car_id_kind",
                table: "car_documents",
                columns: new[] { "owner_id", "car_id", "kind" });

            migrationBuilder.CreateIndex(
                name: "IX_car_photos_car_id_handover_id_stage_angle",
                table: "car_photos",
                columns: new[] { "car_id", "handover_id", "stage", "angle" });

            migrationBuilder.CreateIndex(
                name: "IX_car_photos_handover_id",
                table: "car_photos",
                column: "handover_id");

            migrationBuilder.CreateIndex(
                name: "IX_cars_owner_id",
                table: "cars",
                column: "owner_id");

            migrationBuilder.CreateIndex(
                name: "IX_handovers_car_id",
                table: "handovers",
                column: "car_id");

            migrationBuilder.CreateIndex(
                name: "IX_tour_captures_car_id_slot",
                table: "tour_captures",
                columns: new[] { "car_id", "slot" });

            migrationBuilder.CreateIndex(
                name: "IX_users_username",
                table: "users",
                column: "username",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "car_documents");

            migrationBuilder.DropTable(
                name: "car_photos");

            migrationBuilder.DropTable(
                name: "tour_captures");

            migrationBuilder.DropTable(
                name: "handovers");

            migrationBuilder.DropTable(
                name: "cars");

            migrationBuilder.DropTable(
                name: "users");
        }
    }
}
