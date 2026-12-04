using System.Text.Json;
using System.Text.Json.Nodes;

namespace Rentalink.Api.Services.Recognition;

/// <summary>
/// 一帧车内全景的判读。WindscreenYaw 为 null 表示看不到前挡风；Person 是拍摄者（人、手、杆子）的范围
/// [方位角起, 方位角止, 俯仰角下, 俯仰角上]（度），没有为 null；Zone 见 TourRules.Zones，判断不出为 null。
/// </summary>
public sealed record TourReview(bool InsideCar, string? Zone, double? WindscreenYaw, double[]? Person, bool Blurry, int? SeatRowsAhead = null, bool ThroughTailgate = false)
{
    /// <summary>
    /// 拍摄者的左右位置改用陀螺仪算出的杆子方向（AI 按网格读角度常偏 20–30°），上下范围仍用 AI 的；
    /// 车头方向也按杆子方向定：杆子从侧窗伸进来时和车身垂直，车头只可能在杆子方向 ±90° 两个方向之一，取离 AI 读数近的那个；
    /// 从尾门伸进来时车头就在杆子的正对面。AI 直接读的车头方向常偏 20–60°（2026-12-04 实测），但分左右不会错，
    /// 偏差留给生成漫游时按车身线条细调。区域按新的位置重新推一次。没有杆子方向时原样返回。
    /// </summary>
    public TourReview WithPole(double? poleYaw)
    {
        if (poleYaw is not double pole || !InsideCar)
        {
            return this;
        }

        var low = Math.Min(Person?[2] ?? -15, -15);
        var high = Math.Max(Person?[3] ?? 40, 40);
        double[] person = [TourReviewer.Wrap(pole - PoleHalfWidth), TourReviewer.Wrap(pole + PoleHalfWidth), low, high];
        var windscreen = ThroughTailgate
            ? TourReviewer.Wrap(pole + 180)
            : WindscreenYaw is double read
                ? new[] { TourReviewer.Wrap(pole + 90), TourReviewer.Wrap(pole - 90) }.MinBy(c => Math.Abs(TourReviewer.Wrap(c - read)))
                : (double?)null;
        return this with { Person = person, WindscreenYaw = windscreen, Zone = TourReviewer.Zone(SeatRowsAhead, windscreen, person) };
    }

    /// <summary>拍摄者（人在车窗外、手和杆子伸进来）左右大概占多少度的一半。</summary>
    public const double PoleHalfWidth = 22;
}

/// <summary>
/// 车内全景的 AI 判读：拍的是哪个区域、车头方向、拍摄者在哪、是否模糊。
/// 图由 tools/pano 生成：已按重力转水平，宽 1536，每 30° 一条红色竖线（标方位角），每 30° 一条蓝色横线（标俯仰角）。
/// 只判断怎么拍的，不评价车况。
/// </summary>
public sealed class TourReviewer(IVisionModel model)
{
    private const string System = """
        You review equirectangular 360° photos taken inside a car. The camera is on a pole pushed in through a side window or the open tailgate,
        held by a person standing outside the car.
        Red vertical lines are labelled with yaw angles in degrees (-180 to 180, left to right). Blue horizontal lines are labelled with pitch
        angles in degrees (+60 near the top, 0 at the horizon, -60 near the bottom). The photo has been levelled: roof at the top, floor at the bottom.
        Answer only about how the photo was taken. Do not assess the car's condition.
        """;

    private const string Request = """
        Report:
        - insideCar: is the camera inside the cabin or boot?
        - throughTailgate: true if the camera was pushed in through the open tailgate at the back of the car (you can see the raised
          tailgate door above the opening, the boot floor, and the person standing behind the car); false if through a side window or door.
        - seatRowsAhead: look towards the dashboard and count the rows of seats between the camera and the dashboard that you see from BEHIND
          (seat backs and headrests facing away from you). 0 if the camera is level with the front seats: the steering wheel and the front seats
          are right beside the camera with nothing between it and the dashboard. null if you cannot see the dashboard.
        - windscreenYaw: the yaw at the centre of the front windscreen, read from the red lines; null if you cannot see it.
        - person: the box covering the person holding the camera, their hand, arm and the pole, as [yawFrom, yawTo, pitchFrom, pitchTo] in degrees
          read from the red and blue lines (yawFrom is the left edge; pitchFrom is the lower edge). Include the whole person seen through the window,
          with a few degrees of margin. null if nobody is visible.
        - blurry: is the photo clearly out of focus or smeared?
        """;

    public bool Enabled => model.Enabled;

    public async Task<TourReview> ReviewAsync(byte[] jpeg, CancellationToken cancellationToken)
    {
        var number = () => new JsonObject { ["type"] = "number" };
        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["insideCar"] = new JsonObject { ["type"] = "boolean" },
                ["throughTailgate"] = new JsonObject { ["type"] = "boolean" },
                ["seatRowsAhead"] = new JsonObject { ["type"] = new JsonArray("integer", "null"), ["minimum"] = 0, ["maximum"] = 3 },
                ["windscreenYaw"] = new JsonObject { ["type"] = new JsonArray("number", "null"), ["description"] = "yaw (-180..180) at the centre of the front windscreen; null if not visible" },
                ["person"] = new JsonObject
                {
                    ["type"] = new JsonArray("array", "null"),
                    ["items"] = number(),
                    ["minItems"] = 4,
                    ["maxItems"] = 4,
                    ["description"] = "[yawFrom, yawTo, pitchFrom, pitchTo] in degrees, or null"
                },
                ["blurry"] = new JsonObject { ["type"] = "boolean" }
            },
            ["required"] = new JsonArray("insideCar", "throughTailgate", "seatRowsAhead", "windscreenYaw", "person", "blurry")
        };
        var reply = await model.RunAsync(
            System,
            [new VisionPart.Text(Request), new VisionPart.Jpeg(jpeg)],
            "submit_tour_review",
            "Submit the review of this 360° photo.",
            schema,
            cancellationToken);
        return Parse(reply.Input);
    }

    public static TourReview Parse(JsonElement input)
    {
        double? yaw = input.TryGetProperty("windscreenYaw", out var y) && y.ValueKind == JsonValueKind.Number ? y.GetDouble() : null;
        int? rows = input.TryGetProperty("seatRowsAhead", out var z) && z.ValueKind == JsonValueKind.Number ? z.GetInt32() : null;
        double[]? person = null;
        if (input.TryGetProperty("person", out var p) && p.ValueKind == JsonValueKind.Array && p.GetArrayLength() == 4
            && p.EnumerateArray().All(v => v.ValueKind == JsonValueKind.Number))
        {
            var box = p.EnumerateArray().Select(v => v.GetDouble()).ToArray();
            var pitchLow = Math.Clamp(Math.Min(box[2], box[3]), -90, 90);
            var pitchHigh = Math.Clamp(Math.Max(box[2], box[3]), -90, 90);
            person = [Wrap(box[0]), Wrap(box[1]), pitchLow, pitchHigh];
        }

        yaw = yaw is >= -180 and <= 180 ? yaw : null;
        var inside = Flag(input, "insideCar");
        return new TourReview(inside, inside ? Zone(rows, yaw, person) : null, yaw, person, Flag(input, "blurry"), rows, Flag(input, "throughTailgate"));
    }

    /// <summary>
    /// 区域由程序推出来，不直接问 AI「在哪一排」（实测前后排常说错）：
    /// 拍摄者在镜头正后方（离车头方向 135° 以外）→ 从尾门伸进来的，是第三排；
    /// 否则看前面隔着几排座椅：0 → 前排，1 → 第二排，2 及以上 → 第三排。
    /// </summary>
    public static string? Zone(int? seatRowsAhead, double? windscreenYaw, double[]? person)
    {
        if (person is not null && windscreenYaw is double ws)
        {
            var span = ((person[1] - person[0]) % 360 + 360) % 360;
            var centre = Wrap(person[0] + span / 2 - ws);
            if (Math.Abs(centre) > 135)
            {
                return "third_row";
            }
        }

        return seatRowsAhead switch
        {
            0 => "front_seats",
            1 => "second_row",
            >= 2 => "third_row",
            _ => null
        };
    }

    public static double Wrap(double degrees) => ((degrees + 180) % 360 + 360) % 360 - 180;

    private static bool Flag(JsonElement input, string key) => input.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.True;
}
