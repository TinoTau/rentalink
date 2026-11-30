using System.Net;
using System.Net.Http.Json;
using Rentalink.Api.DTOs;

namespace Rentalink.Api.Tests;

public class PhotoTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly string Photo = Path.Combine(AppContext.BaseDirectory, "sample.jpg");

    [Fact]
    public async Task Listing_photo_is_checked_and_retake_reason_is_returned()
    {
        var client = factory.CreateClient();
        var carId = await TestOwner.CreateCarAsync(client);
        // 车头朝左、车头那端对着镜头 → 拍到的是左前，不是正前
        factory.Model.Replies["submit_photo_check"] = Exterior("front", "left", "right", true);
        var response = await client.PostAsync($"/api/owner/cars/{carId}/photos/front", TestOwner.File(Photo, "front.jpg"));
        var photo = (await response.Content.ReadFromJsonAsync<CarPhotoDto>())!;
        Assert.Equal("retake", photo.Verdict);
        Assert.StartsWith("这张拍到的是「左前 45°」", photo.Reason);
        // 原因存了中英两份：英文页面看同一张照片显示英文
        var english = (await client.GetFromJsonAsync<OwnerCarDto>($"/api/owner/cars/{carId}?culture=en"))!;
        Assert.StartsWith("This shows the \"Front left 45°\" view", english.ListingPhotos.Single(p => p.Id == photo.Id).Reason);

        factory.Model.Replies["submit_photo_check"] = Exterior("front", "middle", "middle", false, "白色");
        await client.PostAsync($"/api/owner/cars/{carId}/photos/front", TestOwner.File(Photo, "front.jpg"));
        var owner = (await client.GetFromJsonAsync<OwnerCarDto>($"/api/owner/cars/{carId}"))!;
        var latest = Assert.Single(owner.ListingPhotos);
        Assert.Equal("pass", latest.Verdict);
        Assert.Equal("白色", owner.Car.ColorName);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync($"/api/owner/cars/{carId}/photos/dashboard", TestOwner.File(Photo, "d.jpg"))).StatusCode);
    }

    [Fact]
    public async Task Handover_photos_can_be_taken_without_login()
    {
        var owner = factory.CreateClient();
        var carId = await TestOwner.CreateCarAsync(owner);
        var created = await owner.PostAsJsonAsync($"/api/owner/cars/{carId}/handovers", new NewHandoverDto { RenterName = "张三" });
        var handover = (await created.Content.ReadFromJsonAsync<HandoverDto>())!;
        Assert.Contains(handover.Angles, a => a.Key == "dashboard");

        factory.Model.Replies["submit_photo_check"] = """{"isDashboard":true,"sharp":true,"odometerKm":"86,420","rangeKm":"213 km","warnings":"无","fuelGaugeFound":true,"fuelHub":{"x":100,"y":100},"fuelE":{"x":60,"y":140},"fuelF":{"x":60,"y":60},"fuelTip":{"x":63.04,"y":84.69}}""";
        var renter = factory.CreateClient();
        var upload = await renter.PostAsync($"/api/handovers/{handover.Id}/photos/pickup/dashboard", TestOwner.File(Photo, "d.jpg"));
        var photo = (await upload.Content.ReadFromJsonAsync<CarPhotoDto>())!;
        Assert.Equal("86420", photo.Readings["odometerKm"]);
        Assert.Equal("6", photo.Readings["fuelEighths"]);
        Assert.Equal("213", photo.Readings["rangeKm"]);
        Assert.Equal(HttpStatusCode.OK, (await renter.GetAsync(photo.Src)).StatusCode);

        // 油量表看不清 → 要重拍
        factory.Model.Replies["submit_photo_check"] = """{"isDashboard":true,"sharp":true,"odometerKm":"86420","rangeKm":null,"warnings":null,"fuelGaugeFound":false}""";
        var unclear = (await (await renter.PostAsync($"/api/handovers/{handover.Id}/photos/pickup/dashboard", TestOwner.File(Photo, "d.jpg"))).Content.ReadFromJsonAsync<CarPhotoDto>())!;
        Assert.Equal("retake", unclear.Verdict);
        Assert.Contains("油量表", unclear.Reason);
        factory.Model.Replies["submit_photo_check"] = """{"isDashboard":true,"sharp":true,"odometerKm":"86420","rangeKm":null,"warnings":"无","fuelGaugeFound":true,"fuelHub":{"x":100,"y":100},"fuelE":{"x":60,"y":140},"fuelF":{"x":60,"y":60},"fuelTip":{"x":63.04,"y":84.69}}""";
        await renter.PostAsync($"/api/handovers/{handover.Id}/photos/pickup/dashboard", TestOwner.File(Photo, "d.jpg"));

        var read = (await renter.GetFromJsonAsync<HandoverDto>($"/api/handovers/{handover.Id}"))!;
        Assert.Single(read.Pickup);
        Assert.Empty(read.Return);
        Assert.Equal(HttpStatusCode.NotFound, (await renter.PostAsync($"/api/handovers/{handover.Id}/photos/during/front", TestOwner.File(Photo, "f.jpg"))).StatusCode);
    }

    private static string Exterior(string end, string frontAt, string rearAt, bool sides, string? color = null) =>
        $$"""{"subject":"car_exterior","endTowardCamera":"{{end}}","frontAt":"{{frontAt}}","rearAt":"{{rearAt}}","sidesVisible":{{(sides ? "true" : "false")}},"carBox":[20,20,80,85],"tilted":false,"sharp":true,"bright":true,"colorName":{{(color is null ? "null" : $"\"{color}\"")}},"colorNameEn":null}""";

    [Theory]
    [InlineData("car_exterior", "front", "left", "right", true, "front_left")]
    [InlineData("car_exterior", "front", "right", "left", true, "front_right")]
    [InlineData("car_exterior", "rear", "left", "right", true, "rear_left")] // 从左后方拍：车尾在右，车头（远端）在左
    [InlineData("car_exterior", "rear", "right", "left", true, "rear_right")]
    [InlineData("car_exterior", "neither", "right", "left", true, "right")]
    [InlineData("car_exterior", "rear", "middle", "middle", false, "rear")]
    [InlineData("car_exterior", "neither", "middle", "middle", true, "unclear")]
    [InlineData("dashboard", "neither", "middle", "middle", false, "dashboard")]
    public void Angle_is_worked_out_from_where_the_front_and_back_are(string subject, string end, string frontAt, string rearAt, bool sides, string expected) =>
        Assert.Equal(expected, Rentalink.Api.Services.Recognition.PhotoChecker.Seen(subject, end, frontAt, rearAt, sides));

    [Theory]
    [InlineData(new double[] { 22, 15, 79, 91 }, "middle", "middle", "ok")] // 正面照，车轮被保险杠挡住也算拍全
    [InlineData(new double[] { 0, 20, 70, 80 }, "left", "right", "cut_front")]
    [InlineData(new double[] { 10, 20, 100, 80 }, "left", "right", "cut_rear")]
    [InlineData(new double[] { 20, 0, 80, 80 }, "middle", "middle", "cut_top")]
    [InlineData(new double[] { 0, 10, 100, 90 }, "left", "right", "too_close")]
    [InlineData(new double[] { 40, 40, 62, 60 }, "middle", "middle", "too_far")]
    public void Framing_is_worked_out_from_the_car_box(double[] box, string frontAt, string rearAt, string expected) =>
        Assert.Equal(expected, Rentalink.Api.Services.Recognition.PhotoChecker.Framing(box, frontAt, rearAt, false));

    [Fact]
    public void Bottom_edge_is_not_judged_on_straight_front_or_rear_shots()
    {
        // 保险杠下面的阴影常被当成车身：正面照不因为「碰到下边」要求重拍，侧面照照常判断
        Assert.Equal("ok", Rentalink.Api.Services.Recognition.PhotoChecker.Framing([22, 15, 79, 100], "middle", "middle", false, straightOn: true));
        Assert.Equal("cut_top", Rentalink.Api.Services.Recognition.PhotoChecker.Framing([21, 0, 78, 100], "middle", "middle", false, straightOn: true));
        Assert.Equal("cut_bottom", Rentalink.Api.Services.Recognition.PhotoChecker.Framing([8, 29, 90, 100], "right", "left", false));
    }

    [Fact]
    public void Retake_hints_say_what_to_change()
    {
        System.Globalization.CultureInfo.CurrentUICulture = new("zh-CN");
        var front = Rentalink.Api.Services.Recognition.PhotoAngles.Find("front")!;
        Assert.Null(Rentalink.Api.Services.Recognition.PhotoChecker.ExteriorReason(front, "front", "ok", true, true));
        Assert.Contains("要绕过去好几个位置", Rentalink.Api.Services.Recognition.PhotoChecker.ExteriorReason(front, "rear", "ok", true, true));
        Assert.Contains("车头没拍全", Rentalink.Api.Services.Recognition.PhotoChecker.ExteriorReason(front, "front", "cut_front", true, true));
        Assert.Contains("模糊", Rentalink.Api.Services.Recognition.PhotoChecker.ExteriorReason(front, "front", "ok", false, true));
        Assert.Contains("油量表", Rentalink.Api.Services.Recognition.PhotoChecker.DashboardReason(true, true, true, false));
        Assert.Equal("3/4", Rentalink.Api.Services.Recognition.PhotoChecker.Fuel(6));
    }

    [Fact]
    public void Fuel_level_comes_from_the_angle_of_the_needle_between_E_and_F()
    {
        // 转轴 (100,100)，E 在左下、F 在左上（相差 90°，弧在左边），指针在 3/4 处
        var at = Rentalink.Api.Services.Recognition.PhotoChecker.FuelFraction((100, 100), (60, 140), (60, 60), (63.04, 84.69));
        Assert.Equal(0.75, at!.Value, 2);
        Assert.Equal(1, Rentalink.Api.Services.Recognition.PhotoChecker.FuelFraction((100, 100), (60, 140), (60, 60), (50, 50))!.Value, 2);
        Assert.Null(Rentalink.Api.Services.Recognition.PhotoChecker.FuelFraction((100, 100), (60, 140), (61, 141), (50, 50)));
    }

    [Fact]
    public void Cof_expiry_is_worked_out_from_the_numbers_beside_the_punched_holes()
    {
        var wof = Rentalink.Api.Services.Recognition.DocumentKinds.Find("wof")!;
        var fields = new Dictionary<string, string?> { ["wofExpiry"] = null };
        var unsure = new HashSet<string>();
        Rentalink.Api.Services.Recognition.DocumentReader.Derive(wof,
            new Dictionary<string, string?> { ["monthBeforeHole"] = "3", ["monthAfterHole"] = "5", ["yearBeforeHole"] = "26", ["yearAfterHole"] = "28" }, fields, unsure);
        Assert.Equal("2027-04-30", fields["wofExpiry"]);
        Assert.Empty(unsure);
        // 两边对不上（3 和 6）→ 填上但要核对
        Rentalink.Api.Services.Recognition.DocumentReader.Derive(wof,
            new Dictionary<string, string?> { ["monthBeforeHole"] = "3", ["monthAfterHole"] = "6", ["yearBeforeHole"] = "26", ["yearAfterHole"] = "28" }, fields, unsure);
        Assert.Contains("wofExpiry", unsure);
    }

    [Theory]
    [InlineData("10-07-27", "2027-07-10")]
    [InlineData("10.9.27", "2027-09-10")]
    [InlineData("1/12/2026", "2026-12-01")]
    public void Handwritten_service_dates_are_day_first(string written, string expected)
    {
        var fields = new Dictionary<string, string?> { ["nextServiceDate"] = "2027-10-07" };
        var unsure = new HashSet<string>();
        Rentalink.Api.Services.Recognition.DocumentReader.DeriveServiceDate(written, fields, unsure);
        Assert.Equal(expected, fields["nextServiceDate"]);
        Rentalink.Api.Services.Recognition.DocumentReader.DeriveServiceDate("10-0?-27", fields, unsure);
        Assert.Contains("nextServiceDate", unsure);
    }

    [Fact]
    public void Unclear_document_values_are_flagged_for_checking_or_typing_in()
    {
        System.Globalization.CultureInfo.CurrentUICulture = new("zh-CN");
        var service = Rentalink.Api.Services.Recognition.DocumentKinds.Find("service")!;
        var guessed = Rentalink.Api.Services.Recognition.DocumentReader.Explain(service,
            new Dictionary<string, string?> { ["nextServiceDate"] = "2027-09-10", ["nextServiceKm"] = "265000" }, new HashSet<string> { "nextServiceKm" }, null);
        Assert.Contains("请对照实物核对：下次保养里程", guessed);
        var missing = Rentalink.Api.Services.Recognition.DocumentReader.Explain(service,
            new Dictionary<string, string?> { ["nextServiceDate"] = "2027-09-10", ["nextServiceKm"] = null }, new HashSet<string>(), null);
        Assert.Contains("重新拍一张上传，或直接在下面手动填写", missing);
        Assert.Null(Rentalink.Api.Services.Recognition.DocumentReader.Explain(service,
            new Dictionary<string, string?> { ["nextServiceDate"] = "2027-09-10", ["nextServiceKm"] = "265000" }, new HashSet<string>(), null));
    }

    [Fact]
    public async Task Without_ai_photos_are_saved_unchecked_and_documents_are_manual()
    {
        var client = factory.CreateClient();
        var carId = await TestOwner.CreateCarAsync(client);
        factory.Model.Enabled = false;
        try
        {
            var photo = (await (await client.PostAsync($"/api/owner/cars/{carId}/photos/left", TestOwner.File(Photo, "l.jpg"))).Content.ReadFromJsonAsync<CarPhotoDto>())!;
            Assert.Equal("unchecked", photo.Verdict);
            var document = (await (await client.PostAsync($"/api/owner/cars/{carId}/documents/rego", TestOwner.File(Photo, "r.jpg"))).Content.ReadFromJsonAsync<DocumentDto>())!;
            Assert.Equal("manual", document.Status);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync($"/api/owner/cars/{carId}/tour", TestOwner.File(Photo, "a.insv"))).StatusCode);
        }
        finally
        {
            factory.Model.Enabled = true;
        }
    }
}
