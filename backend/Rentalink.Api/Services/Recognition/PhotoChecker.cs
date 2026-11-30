using System.Text.Json;
using System.Text.Json.Nodes;

using Rentalink.Api.Services;

namespace Rentalink.Api.Services.Recognition;

/// <summary>车外引导拍照的一个角度。车主登记和取车、还车用同一套角度，照片才好对照。</summary>
public sealed record PhotoAngle(string Key, LocalText Label, LocalText Tip, string Prompt);

public static class PhotoAngles
{
    /// <summary>左、右按站在车尾、面朝车头时的左右（新西兰右舵车：右侧是驾驶座一侧）。</summary>
    public static readonly IReadOnlyList<PhotoAngle> All =
    [
        new("front", new("正前方", "Front"), new("站在车头正前方 3–4 米，整辆车在框内。", "Stand 3–4 m in front of the car with the whole car in frame."),
            "the car seen straight from the front"),
        new("front_left", new("左前 45°", "Front left 45°"), new("站在车头左前方斜 45°。", "Stand at the front-left corner, at 45°."),
            "the car seen from its front-left corner (front and the left/passenger side)"),
        new("left", new("左侧", "Left side"), new("站在车的左侧（副驾一侧）正中。", "Stand level with the middle of the left (passenger) side."),
            "the car's left (passenger) side, side-on"),
        new("rear_left", new("左后 45°", "Rear left 45°"), new("站在车尾左后方斜 45°。", "Stand at the rear-left corner, at 45°."),
            "the car seen from its rear-left corner"),
        new("rear", new("正后方", "Rear"), new("站在车尾正后方 3–4 米。", "Stand 3–4 m behind the car."),
            "the car seen straight from the back"),
        new("rear_right", new("右后 45°", "Rear right 45°"), new("站在车尾右后方斜 45°。", "Stand at the rear-right corner, at 45°."),
            "the car seen from its rear-right corner"),
        new("right", new("右侧", "Right side"), new("站在车的右侧（驾驶座一侧）正中。", "Stand level with the middle of the right (driver) side."),
            "the car's right (driver) side, side-on"),
        new("front_right", new("右前 45°", "Front right 45°"), new("站在车头右前方斜 45°。", "Stand at the front-right corner, at 45°."),
            "the car seen from its front-right corner"),
        new("dashboard", new("仪表盘", "Dashboard"), new("坐进驾驶座，点火后拍仪表盘：里程、油量、警告灯。", "Sit in the driver's seat, turn the ignition on and shoot the dashboard: odometer, fuel and warning lights."),
            "the instrument cluster / dashboard of the car")
    ];

    /// <summary>车主登记只拍外观 8 个角度（里程在登记资料「仪表盘」里确认）；交接另加仪表盘。</summary>
    public static IReadOnlyList<PhotoAngle> ForStage(string stage) =>
        stage == "listing" ? All.Where(angle => angle.Key != "dashboard").ToList() : All;

    public static PhotoAngle? Find(string key) => All.FirstOrDefault(angle => angle.Key == key);
}

/// <summary>AI 只检查照片拍得对不对；不判断车况、不找划痕。Seen：AI 看出来实际拍的是哪个角度（车外照片才有）。</summary>
/// <summary>ColorHex：车身颜色（正前方那张才读），用来在列表里画色块。</summary>
public sealed record PhotoCheck(bool Pass, LocalText? Reason, string? ColorName, string? ColorNameEn, Dictionary<string, string?> Readings, string? Seen = null, string? ColorHex = null);

/// <summary>
/// 车外照片的检查。不直接问 AI「这是哪个角度」（左右很容易判反），而是问它看到的几何关系：
/// 哪一端朝着镜头、车头指向画面哪一边、有没有看到整条侧面——角度由代码推出来。
/// 用 2026-11-29 那台 Alphard 的 8 张实拍、和左右镜像后的 8 张试过，推出来的角度都对（镜像的错了 1 张）。
/// 没拍对时，提示也由代码生成：现在站在哪、该走到哪、哪里没拍全，比让 AI 自由发挥更准。
/// </summary>
public sealed class PhotoChecker(IVisionModel model, ILogger<PhotoChecker> logger)
{
    private const string ExteriorSystem = """
        You check photos that a car owner or renter takes with a phone, step by step, to record a car's appearance.
        Only judge how the photo was taken. Do NOT assess damage, scratches or the car's condition.

        Describe where things are in the picture, treating it as a flat image:
        - endTowardCamera: which end of the car faces the camera. "front" if you see the headlights, grille and front number plate; "rear" if you see the tail lights, tailgate and rear plate; "neither" for a pure side view.
        - frontAt: in which third of the image is the very front of the car (headlights, front bumper)? "left", "middle" or "right". For a 3/4 view from behind, the front is the far end of the visible side (look for the front wheel, front door and side mirror).
        - rearAt: in which third of the image is the very back of the car (tail lights, rear bumper)? "left", "middle" or "right". For a 3/4 view from the front, the back is the far end of the visible side.
        - sidesVisible: true when one long side of the car is clearly visible (a 3/4 corner view or a side view).
        - carBox: the smallest box around the whole car body including wheels and mirrors, as percentages of the image: [left, top, right, bottom], 0-100 from the image's left / top edge. If part of the car is outside the image, use 0 or 100 on that edge.
        """;

    private const string DashboardSystem = """
        You check photos that a car owner or renter takes with a phone to record a car's dashboard at pick-up and return.
        Only judge whether the photo was taken correctly and read the gauges. Do NOT assess the car's condition.
        Read exactly what is shown; use null for anything you cannot read, never guess.
        """;

    /// <summary>车外 8 个角度，按绕车一圈的顺序。</summary>
    private static readonly string[] Ring = ["front", "front_left", "left", "rear_left", "rear", "rear_right", "right", "front_right"];

    public bool Enabled => model.Enabled;

    public Task<PhotoCheck> CheckAsync(PhotoAngle angle, byte[] jpeg, CancellationToken cancellationToken) =>
        angle.Key == "dashboard" ? DashboardAsync(angle, jpeg, cancellationToken) : ExteriorAsync(angle, jpeg, cancellationToken);

    private async Task<PhotoCheck> ExteriorAsync(PhotoAngle angle, byte[] jpeg, CancellationToken cancellationToken)
    {
        JsonObject Enum(params string[] values) => new() { ["type"] = "string", ["enum"] = new JsonArray([.. values.Select(v => (JsonNode)v)]) };
        var properties = new JsonObject
        {
            ["subject"] = Enum("car_exterior", "dashboard", "interior", "other"),
            ["endTowardCamera"] = Enum("front", "rear", "neither"),
            ["frontAt"] = Enum("left", "middle", "right"),
            ["rearAt"] = Enum("left", "middle", "right"),
            ["sidesVisible"] = new JsonObject { ["type"] = "boolean" },
            ["carBox"] = new JsonObject
            {
                ["type"] = "array", ["minItems"] = 4, ["maxItems"] = 4,
                ["items"] = new JsonObject { ["type"] = "number", ["minimum"] = 0, ["maximum"] = 100 }
            },
            ["tilted"] = new JsonObject { ["type"] = "boolean", ["description"] = "the horizon / car is clearly tilted" },
            ["sharp"] = new JsonObject { ["type"] = "boolean" },
            ["bright"] = new JsonObject { ["type"] = "boolean" }
        };
        if (angle.Key == "front")
        {
            properties["colorName"] = new JsonObject { ["type"] = "string", ["description"] = "body colour in Chinese, e.g. 白色, 珍珠白" };
            properties["colorNameEn"] = new JsonObject { ["type"] = "string", ["description"] = "body colour in English, e.g. White, Pearl white" };
            properties["colorHex"] = new JsonObject { ["type"] = "string", ["description"] = "the body paint colour as #rrggbb, as it looks in good light" };
        }

        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = properties,
            ["required"] = new JsonArray([.. properties.Select(p => (JsonNode)p.Key)])
        };
        var reply = await model.RunAsync(
            ExteriorSystem,
            [new VisionPart.Text("Describe this photo of a car."), new VisionPart.Jpeg(jpeg)],
            "submit_photo_check",
            "Submit how the photo was taken.",
            schema,
            cancellationToken);
        var input = reply.Input;
        var frontAt = Read(input, "frontAt");
        var rearAt = Read(input, "rearAt");
        var seen = Seen(Read(input, "subject"), Read(input, "endTowardCamera"), frontAt, rearAt, Flag(input, "sidesVisible"));
        double[]? box = input.TryGetProperty("carBox", out var b) && b.ValueKind == JsonValueKind.Array && b.GetArrayLength() == 4
            ? [.. b.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.Number ? x.GetDouble() : double.NaN)]
            : null;
        var framing = Framing(box, frontAt, rearAt, Flag(input, "tilted"), seen is "front" or "rear");
        var reason = Text.Both(() => ExteriorReason(angle, seen, framing, Flag(input, "sharp"), Flag(input, "bright")));
        // 拍错时方便查：AI 看到了什么、程序怎么判的
        logger.LogInformation("Photo check {Angle}: seen {Seen}, front {FrontAt}, rear {RearAt}, box {Box}, framing {Framing}, colour {Colour}",
            angle.Key, seen, frontAt, rearAt, box is null ? "-" : string.Join(",", box.Select(x => Math.Round(x))), framing, Read(input, "colorHex"));
        var hex = Read(input, "colorHex");
        return new PhotoCheck(reason is null, reason, Read(input, "colorName"), Read(input, "colorNameEn"), [], seen,
            hex is not null && System.Text.RegularExpressions.Regex.IsMatch(hex, "^#[0-9a-fA-F]{6}$") ? hex.ToLowerInvariant() : null);
    }

    /// <summary>
    /// 从位置关系推出角度。不直接问 AI「车头朝哪边」：实测同一张照片缩放到不同大小，回答会整体翻过来。
    /// 改问车头、车尾各在画面的哪三分之一，车头在车尾左边 ⇔ 车头朝画面左 ⇔ 看到的是车的左侧（左前、左侧、左后）。
    /// 再看哪一端朝着镜头：车头 → 前方的角，车尾 → 后方的角，都不是 → 正侧面。
    /// （2026-11-30 实测：两台车 16 张照片加镜像，1280 像素下 48/48。）
    /// </summary>
    public static string Seen(string? subject, string? end, string? frontAt, string? rearAt, bool sideVisible)
    {
        if (subject != "car_exterior")
        {
            return subject is "dashboard" or "interior" ? subject : "other";
        }

        int? Third(string? at) => at switch { "left" => 0, "middle" => 1, "right" => 2, _ => null };
        var (front, rear) = (Third(frontAt), Third(rearAt));
        if (!sideVisible || front is null || rear is null || front == rear)
        {
            return end switch { "front" => "front", "rear" => "rear", _ => "unclear" };
        }

        var side = front < rear ? "left" : "right";
        return end switch { "front" => $"front_{side}", "rear" => $"rear_{side}", _ => side };
    }

    /// <summary>
    /// 取景由程序按车的边框（占画面的百分比 [左, 上, 右, 下]）判断，不让 AI 主观说「没拍全」（实测正面照常被误判车顶没拍全）：
    /// 碰到画面边缘 → 那一边没拍全（左右两边按车头 / 车尾在哪边说）；车在画面里太小 → 太远。
    /// 正前方 / 正后方不看下边：保险杠下面的阴影常被当成车身，实测一张下面留了 9% 草地的正面照，AI 每次都说车碰到了下边。
    /// </summary>
    public static string Framing(double[]? box, string? frontAt, string? rearAt, bool tilted, bool straightOn = false)
    {
        if (box is not [var l, var t, var r, var b] || box.Any(double.IsNaN) || r <= l || b <= t)
        {
            return tilted ? "tilted" : "ok";
        }

        var (left, top, right, bottom) = (l <= Edge, t <= Edge, r >= 100 - Edge, !straightOn && b >= 100 - Edge);
        if ((left && right) || (top && bottom))
        {
            return "too_close";
        }

        string Side(string where) => frontAt == where ? "cut_front" : rearAt == where ? "cut_rear" : "cut_side";
        if (left)
        {
            return Side("left");
        }

        if (right)
        {
            return Side("right");
        }

        if (top)
        {
            return "cut_top";
        }

        if (bottom)
        {
            return "cut_bottom";
        }

        if (r - l < MinWidth && b - t < MinHeight)
        {
            return "too_far";
        }

        return tilted ? "tilted" : "ok";
    }

    /// <summary>边框离画面边缘不到这么多（%）算碰到边。</summary>
    private const double Edge = 1;

    /// <summary>车宽不到画面的这么多、车高也不到这么多（%）算太远（正面照车本来就窄，所以两个都要小）。</summary>
    private const double MinWidth = 30, MinHeight = 30;

    /// <summary>没拍对时的提示；拍对了返回 null。先说角度，再说哪里没拍全，最后说清晰度和亮度。</summary>
    public static string? ExteriorReason(PhotoAngle angle, string seen, string framing, bool sharp, bool bright)
    {
        var target = angle.Tip.ToString();
        if (seen is "dashboard" or "interior" or "other")
        {
            return Text.L($"这张不是车外的照片。{target}", $"This isn't a photo of the outside of the car. {target}");
        }

        if (seen == "unclear")
        {
            return Text.L($"看不出是从哪个角度拍的。{target}", $"It isn't clear which angle this is. {target}");
        }

        if (seen != angle.Key && PhotoAngles.Find(seen) is PhotoAngle actual)
        {
            var steps = Math.Abs(Array.IndexOf(Ring, seen) - Array.IndexOf(Ring, angle.Key));
            steps = Math.Min(steps, Ring.Length - steps);
            var far = steps >= 2 ? Text.L("（要绕过去好几个位置）", " (several positions round the car)") : "";
            return Text.L(
                $"这张拍到的是「{actual.Label.Zh}」，要拍的是「{angle.Label.Zh}」{far}。{target}",
                $"This shows the \"{actual.Label.En}\" view, but this step needs \"{angle.Label.En}\"{far}. {target}");
        }

        var cut = framing switch
        {
            "too_close" => Text.L("离车太近，车没拍全。往后退几步，让整辆车进框、四周留一点空。", "You're too close and the car is cut off. Step back so the whole car fits with a little space round it."),
            "cut_front" => Text.L("车头没拍全。往后退一点，或把镜头往车头那边移。", "The front of the car is cut off. Step back a little or aim towards the front."),
            "cut_rear" => Text.L("车尾没拍全。往后退一点，或把镜头往车尾那边移。", "The back of the car is cut off. Step back a little or aim towards the back."),
            "cut_top" => Text.L("车顶没拍全。把手机放低一点、镜头稍微朝上，或往后退。", "The roof is cut off. Lower the phone and tilt up slightly, or step back."),
            "cut_bottom" => Text.L("车轮和保险杠底部没拍全。镜头稍微朝下，或往后退。", "The wheels and bottom of the bumper are cut off. Tilt down slightly or step back."),
            "cut_side" => Text.L("车没拍全。往后退几步，让整辆车进框、四周留一点空。", "Part of the car is cut off. Step back so the whole car fits with a little space round it."),
            "tilted" => Text.L("照片歪了。把手机拿平、和地面平行再拍。", "The photo is tilted. Hold the phone level and try again."),
            "too_far" => Text.L("离车太远，车在画面里太小。往前走几步，让车占满取景框的大部分。", "You're too far away and the car looks small. Walk a few steps closer so it fills most of the frame."),
            _ => null
        };
        if (cut is not null)
        {
            return cut;
        }

        if (!sharp)
        {
            return Text.L("照片模糊。拿稳手机，点一下屏幕上的车对好焦再拍。", "The photo is blurry. Hold the phone steady and tap the car on screen to focus first.");
        }

        return bright ? null : Text.L("太暗，看不清车身。换到光线好的地方，或白天再拍。", "Too dark to see the bodywork. Move somewhere brighter or shoot in daylight.");
    }

    /// <summary>
    /// 仪表盘：读总里程、续航里程、警告灯和油量，取车和还车时对照。里程或油量读不出来就要重拍。
    /// 油量不直接问 AI「几格」（实测同一张照片会读成 1/8 或 6/8，指针在 F 附近）：改问油表上 F、E、指针转轴、指针尖的位置，
    /// 由程序按角度算出在 E 到 F 之间的几分之几。单次仍有 ±1 格的偏差和偶尔的离群值，所以同时读 3 次取中位数。
    /// 读出来的油量是参考，交接时双方当面确认（可以改），照片本身才是凭证。
    /// （2026-11-30 实测两张真实仪表盘各 8 次：单次多在真实值 ±1 格内，离群约 1/8；里程 16/16。）
    /// </summary>
    private async Task<PhotoCheck> DashboardAsync(PhotoAngle angle, byte[] jpeg, CancellationToken cancellationToken)
    {
        JsonObject Point(string description) => new()
        {
            ["type"] = "object",
            ["properties"] = new JsonObject { ["x"] = new JsonObject { ["type"] = "number" }, ["y"] = new JsonObject { ["type"] = "number" } },
            ["required"] = new JsonArray("x", "y"),
            ["description"] = description
        };
        var properties = new JsonObject
        {
            ["isDashboard"] = new JsonObject { ["type"] = "boolean" },
            ["sharp"] = new JsonObject { ["type"] = "boolean", ["description"] = "odometer digits and gauges are sharp, not blurred or hidden by glare" },
            ["odometerKm"] = new JsonObject { ["type"] = new JsonArray("string", "null"), ["description"] = "total odometer (ODO) in km, digits only; not the trip meter or the range" },
            ["rangeKm"] = new JsonObject { ["type"] = new JsonArray("string", "null"), ["description"] = "distance to empty in km, only if the display is labelled as range / distance to empty (e.g. 航続可能距離); NOT average fuel economy (km/L); digits only" },
            ["warnings"] = new JsonObject { ["type"] = new JsonArray("string", "null"), ["description"] = $"short names of warning lights that are clearly lit, comma separated, in {(Text.English ? "English" : "Simplified Chinese")}, or {Text.L("无", "none")}" },
            ["fuelGaugeFound"] = new JsonObject { ["type"] = "boolean", ["description"] = "the fuel gauge with its F and E marks and needle is visible" },
            ["fuelF"] = Point("centre of the letter F on the FUEL gauge (the one with the fuel pump symbol)"),
            ["fuelE"] = Point("centre of the letter E on the fuel gauge"),
            ["fuelHub"] = Point("centre of the round hub the fuel needle turns around"),
            ["fuelTip"] = Point("the tip of the fuel needle (its outer end, away from the hub)")
        };
        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = properties,
            ["required"] = new JsonArray([.. properties.Select(p => (JsonNode)p.Key)])
        };
        var replies = await Task.WhenAll(Enumerable.Range(0, FuelReads).Select(_ => model.RunAsync(
            DashboardSystem,
            [new VisionPart.Text("Locate the fuel gauge parts and read the displays."), new VisionPart.Jpeg(jpeg)],
            "submit_photo_check",
            "Submit the dashboard readings.",
            (JsonObject)schema.DeepClone(), // 每次请求各用一份：同一个 JSON 节点不能同时挂在几个请求里
            cancellationToken)));
        var inputs = replies.Select(r => r.Input).ToList();

        string? Most(Func<JsonElement, string?> read) => inputs.Select(read).Where(v => v is not null)
            .GroupBy(v => v).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
        var odometer = Most(i => Digits(Read(i, "odometerKm")));
        var fractions = inputs.Where(i => Flag(i, "fuelGaugeFound"))
            .Select(i => FuelFraction(Pt(i, "fuelHub"), Pt(i, "fuelE"), Pt(i, "fuelF"), Pt(i, "fuelTip")))
            .OfType<double>().OrderBy(x => x).ToList();
        int? eighths = fractions.Count == 0 ? null : (int)Math.Round(fractions[fractions.Count / 2] * 8);
        var first = inputs[0];
        var readings = new Dictionary<string, string?>
        {
            ["odometerKm"] = odometer,
            ["fuel"] = Fuel(eighths),
            ["fuelEighths"] = eighths?.ToString(),
            ["rangeKm"] = Most(i => Digits(Read(i, "rangeKm"))),
            ["warnings"] = Read(first, "warnings")
        };
        var reason = Text.Both(() => DashboardReason(inputs.Count(i => Flag(i, "isDashboard")) * 2 > inputs.Count, inputs.Any(i => Flag(i, "sharp")), odometer is not null, eighths is not null));
        return new PhotoCheck(reason is null, reason, null, null, readings);
    }

    /// <summary>同一张仪表盘读几次（油量取中位数）。</summary>
    private const int FuelReads = 3;

    private static (double X, double Y)? Pt(JsonElement input, string name)
    {
        if (!input.TryGetProperty(name, out var p))
        {
            return null;
        }

        // 模型偶尔会写成 [x, y] 或 [[x, y]]
        while (p.ValueKind == JsonValueKind.Array && p.GetArrayLength() == 1)
        {
            p = p[0];
        }

        return p.ValueKind switch
        {
            JsonValueKind.Object when p.TryGetProperty("x", out var x) && p.TryGetProperty("y", out var y)
                && x.ValueKind == JsonValueKind.Number && y.ValueKind == JsonValueKind.Number => (x.GetDouble(), y.GetDouble()),
            JsonValueKind.Array when p.GetArrayLength() == 2 && p[0].ValueKind == JsonValueKind.Number && p[1].ValueKind == JsonValueKind.Number
                => (p[0].GetDouble(), p[1].GetDouble()),
            _ => null
        };
    }

    /// <summary>指针在 E 到 F 之间的位置（0 = E，1 = F）：从转轴看过去，E、F、指针尖三个方向的夹角之比。</summary>
    public static double? FuelFraction((double X, double Y)? hub, (double X, double Y)? e, (double X, double Y)? f, (double X, double Y)? tip)
    {
        if (hub is not { } h || e is not { } pe || f is not { } pf || tip is not { } pt)
        {
            return null;
        }

        double Angle((double X, double Y) p) => Math.Atan2(p.Y - h.Y, p.X - h.X);
        double Turn(double from, double to) => Math.IEEERemainder(to - from, 2 * Math.PI);
        var span = Turn(Angle(pe), Angle(pf));
        if (Math.Abs(span) < 0.2)
        {
            return null; // E 和 F 几乎在同一个方向：位置读错了
        }

        return Math.Clamp(Turn(Angle(pe), Angle(pt)) / span, 0, 1);
    }

    /// <summary>油量按 1/8 显示：0 → 空，8 → 满。</summary>
    public static string? Fuel(int? eighths) => eighths switch
    {
        null => null,
        0 => Text.L("空（E）", "Empty (E)"),
        8 => Text.L("满（F）", "Full (F)"),
        4 => "1/2",
        _ => eighths % 2 == 0 ? $"{eighths / 2}/4" : $"{eighths}/8"
    };

    public static string? DashboardReason(bool isDashboard, bool sharp, bool odometer, bool fuel)
    {
        if (!isDashboard)
        {
            return Text.L("这张不是仪表盘。坐进驾驶座、点火后，正对仪表盘拍。", "This isn't the dashboard. Sit in the driver's seat, turn the ignition on and shoot the dashboard straight on.");
        }

        var missing = new List<string>();
        if (!odometer)
        {
            missing.Add(Text.L("总里程", "the odometer"));
        }

        if (!fuel)
        {
            missing.Add(Text.L("油量表", "the fuel gauge"));
        }

        if (missing.Count > 0)
        {
            return Text.L(
                $"看不清{string.Join("和", missing)}。点火让仪表亮起来，正对仪表盘、避开反光再拍；里程要显示总里程（ODO），不是小计里程。",
                $"Can't read {string.Join(" or ", missing)}. Turn the ignition on, shoot straight on without glare, and make sure the display shows the total odometer (ODO), not a trip meter.");
        }

        return sharp ? null : Text.L("照片模糊。拿稳手机、对好焦再拍。", "The photo is blurry. Hold steady and focus first.");
    }

    private static string? Digits(string? value)
    {
        var digits = value is null ? "" : new string(value.Where(char.IsDigit).ToArray());
        return digits.Length == 0 ? null : digits;
    }

    private static bool Flag(JsonElement input, string key) => input.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.True;

    private static string? Read(JsonElement input, string key) =>
        input.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!.Trim()
            : null;
}
