using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rentalink.Api.Data.Migrations
{
    /// <summary>
    /// 照片检查的重拍原因、资料识别的说明改存中英两份（jsonb：{"zh":…,"en":…}），英文页面不再显示中文说明。
    /// 以前只存了一种语言：两份先都放原文；网站自带的几句（保养贴纸看不清、模拟保单）换成正式的中英两份。
    /// </summary>
    public partial class BilingualNotes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER TABLE car_photos ALTER COLUMN reason TYPE jsonb
                    USING CASE WHEN reason IS NULL THEN NULL ELSE jsonb_build_object('zh', reason, 'en', reason) END;
                ALTER TABLE car_documents ALTER COLUMN error TYPE jsonb
                    USING CASE WHEN error IS NULL THEN NULL ELSE jsonb_build_object('zh', error, 'en', error) END;
                UPDATE car_documents SET error = jsonb_build_object('zh', error->>'zh',
                    'en', 'Hard to read, so the most likely reading has been filled in. Please check against the real thing: Next service date, Next service at (km).')
                    WHERE error->>'zh' = '看不太清，已按最可能的读数填上，请对照实物核对：下次保养日期、下次保养里程（公里）。';
                UPDATE car_documents SET error = jsonb_build_object('zh', error->>'zh',
                    'en', 'Simulated data: there is no real policy yet; the insurer and policy number are made up.')
                    WHERE error->>'zh' = '模拟数据：还没有真实保单，保险公司和保单号都是虚构的。';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER TABLE car_photos ALTER COLUMN reason TYPE text USING reason->>'zh';
                ALTER TABLE car_documents ALTER COLUMN error TYPE text USING error->>'zh';
                """);
        }
    }
}
