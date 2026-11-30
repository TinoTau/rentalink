using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rentalink.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class English : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 原来的中文错误说明转成 {zh, en}，英文先用同一段中文。
            migrationBuilder.Sql("""
                ALTER TABLE tour_captures ALTER COLUMN error TYPE jsonb
                USING CASE WHEN error IS NULL THEN NULL ELSE jsonb_build_object('zh', error, 'en', error) END;
                """);

            migrationBuilder.AddColumn<string>(
                name: "color_name_en",
                table: "cars",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "fuel_rule_en",
                table: "cars",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "rules_en",
                table: "cars",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "color_name_en",
                table: "cars");

            migrationBuilder.DropColumn(
                name: "fuel_rule_en",
                table: "cars");

            migrationBuilder.DropColumn(
                name: "rules_en",
                table: "cars");

            migrationBuilder.Sql("ALTER TABLE tour_captures ALTER COLUMN error TYPE text USING error->>'zh';");
        }
    }
}
