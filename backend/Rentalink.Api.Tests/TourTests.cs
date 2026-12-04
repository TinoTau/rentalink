using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Rentalink.Api.DTOs;
using Rentalink.Api.Models;
using Rentalink.Api.Services.Recognition;
using Rentalink.Api.Services.Tour;

namespace Rentalink.Api.Tests;

public class TourTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static PanoCandidate Candidate(double exposure = 0.4, double error = 0.05, string image = "cand-0.jpg") =>
        new(1, image, "review-0.jpg", error, exposure);

    private static TourReview Review(double? yaw = 10, double[]? person = null, bool blurry = false, bool inside = true, string? zone = "front_seats") =>
        new(inside, zone, yaw, person, blurry);

    [Fact]
    public void Frame_with_the_smallest_person_is_chosen_and_zone_is_the_majority()
    {
        var (choice, zone, problems) = TourProcessing.Choose(
            [
                (Candidate(image: "cand-0.jpg"), Review(person: [40, 100, -20, 30])),
                (Candidate(image: "cand-1.jpg"), Review(yaw: -20, person: [60, 90, -10, 20], zone: "second_row")),
                (Candidate(image: "cand-2.jpg"), Review(blurry: true))
            ],
            "files/x");
        Assert.Empty(problems);
        Assert.Equal("files/x/cand-1.jpg", choice!.Image);
        Assert.Equal(-20, choice.WindscreenYaw);
        Assert.Equal([60, 90, -10, 20], choice.Person);
        Assert.Equal("front_seats", zone);
    }

    [Fact]
    public void Retake_reasons_come_from_the_least_bad_frame()
    {
        var (choice, _, problems) = TourProcessing.Choose(
            [(Candidate(exposure: 0.1), Review(blurry: true)), (Candidate(), Review(yaw: null))],
            "files/x");
        Assert.Null(choice);
        Assert.Equal(["no_windscreen"], problems.Select(p => p.Code));
        Assert.Contains("前挡风", problems[0].Message);
    }

    [Fact]
    public void Review_reply_is_cleaned_up()
    {
        var review = TourReviewer.Parse(JsonDocument.Parse("""
            {"insideCar": true, "seatRowsAhead": null, "windscreenYaw": -14, "person": [170, -160, 25, -5], "blurry": false}
            """).RootElement);
        Assert.Equal("third_row", review.Zone); // 拍摄者在镜头正后方：从尾门伸进来的
        Assert.Equal(-14, review.WindscreenYaw);
        Assert.Equal([170, -160, -5, 25], review.Person);
    }

    [Theory]
    [InlineData(0, 0.0, 80.0, "front_seats")]
    [InlineData(1, 0.0, -90.0, "second_row")]
    [InlineData(2, 0.0, 90.0, "third_row")]
    [InlineData(1, -40.0, 140.0, "third_row")] // 拍摄者在车头方向 180° 处
    [InlineData(null, 0.0, 90.0, null)]
    public void Zone_is_worked_out_from_rows_ahead_and_where_the_photographer_stands(int? rows, double windscreen, double personYaw, string? expected) =>
        Assert.Equal(expected, TourReviewer.Zone(rows, windscreen, [personYaw - 10, personYaw + 10, -10, 30]));

    [Fact]
    public void Photographer_position_comes_from_the_pole_not_the_ai_box()
    {
        // AI 把拍摄者读在 40–70°（偏了），陀螺仪说杆子在 90°
        var review = new TourReview(true, "second_row", -20, [40, 70, 0, 30], false, 1).WithPole(90);
        Assert.Equal([68, 112, -15, 40], review.Person);
        // 从侧窗伸进来：车头在杆子 ±90° 之一，取离 AI 读数（-20°，偏了 20°）近的 0°；拍摄者在侧面 → 按前面隔几排算
        Assert.Equal((0.0, "second_row"), (review.WindscreenYaw!.Value, review.Zone));
        // 2026-12-04：从副驾车窗伸进去，AI 把车头读成 -150°（实际约 180°）→ 取 176°
        Assert.Equal(176.3, new TourReview(true, "front_seats", -150, null, false, 0).WithPole(86.3).WindscreenYaw!.Value, 1);
        // 从尾门伸进来：车头就在杆子正对面，不管 AI 读成多少；拍摄者在正后方 → 第三排
        var tailgate = new TourReview(true, "second_row", -177, null, false, 1, ThroughTailgate: true).WithPole(88.9);
        Assert.Equal((-91.1, "third_row"), (Math.Round(tailgate.WindscreenYaw!.Value, 1), tailgate.Zone));
    }

    [Fact]
    public void Leftover_person_asks_for_a_reshoot_and_a_patch_asks_for_a_look()
    {
        System.Globalization.CultureInfo.CurrentUICulture = new("zh-CN");
        var car = new Rentalink.Api.Models.Car
        {
            TourNodes = [new("n1", "third_row", "f.jpg", null, [0, 0, -4], false, 178), new("n2", "second_row:left", "g.jpg", null, [0, 0, -2], false, -100)]
        };
        var left = TourRules.WarningFor(car, "person_left:n1");
        Assert.Equal(("reshoot", "n1", 178.0), (left.Action, left.NodeId, left.Yaw));
        Assert.Contains("人站远一点", left.Text);
        var erased = TourRules.WarningFor(car, "erased:n2");
        Assert.Equal(("check", "n2", -100.0), (erased.Action, erased.NodeId, erased.Yaw));
        Assert.Contains("第二排左侧", erased.Text);
        Assert.Contains("自动抹掉", erased.Text);
    }

    [Fact]
    public void Nodes_are_ordered_front_to_back_and_named_by_side()
    {
        var ordered = TourProcessing.Order(
        [
            new("a", "a.jpg", "a.png", [0.0, 0, -2.5], "pair", "second_row"),
            new("b", "b.jpg", "b.png", [0.5, 0, 0.2], "pair", "front_seats"),
            new("c", "c.jpg", "c.png", [-0.1, 0, 0], "pair", "front_seats"),
            new("d", "d.jpg", "d.png", [0.0, 0, -5], "none", "third_row")
        ]);
        Assert.Equal(["b", "c", "a", "d"], ordered.Select(n => n.Node.Id));
        Assert.Equal(["front_seats:right", "front_seats:left", "second_row", "third_row"], ordered.Select(n => n.Label));
        Assert.Equal("前排右侧", TourRules.NodeLabel("front_seats:right"));
    }

    [Fact]
    public void Clips_more_than_an_hour_apart_get_a_warning()
    {
        var start = DateTimeOffset.Parse("2026-11-20T06:00:00Z");
        TourCapture Capture(int minutes) => new() { Id = Guid.NewGuid(), CapturedAt = start.AddMinutes(minutes) };
        Assert.Empty(TourProcessing.Warnings([Capture(0), Capture(50)]));
        var late = Capture(75);
        var warning = Assert.Single(TourProcessing.Warnings([Capture(0), Capture(20), late]));
        Assert.Equal($"session_gap:{late.Id:N}", warning);
        var car = new Car { TourNodes = [new TourNode(late.Id.ToString("N"), "third_row", "x.jpg", null, [0, 0, 0], false)] };
        Assert.Contains("第三排", TourRules.Warning(car, warning));
    }

    [Fact]
    public async Task Only_insv_files_are_accepted_and_state_lists_the_guide()
    {
        var client = factory.CreateClient();
        var carId = await TestOwner.CreateCarAsync(client);
        var response = await client.PostAsync($"/api/owner/cars/{carId}/tour", TestOwner.File(Path.Combine(AppContext.BaseDirectory, "sample.jpg"), "export.mp4"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var state = await client.GetFromJsonAsync<TourStateDto>($"/api/owner/cars/{carId}/tour");
        Assert.Empty(state!.Captures);
        Assert.NotEmpty(state.Guide);
        Assert.False(state.Building);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/owner/cars/{carId}/tour/{Guid.NewGuid()}")).StatusCode);
    }
}
