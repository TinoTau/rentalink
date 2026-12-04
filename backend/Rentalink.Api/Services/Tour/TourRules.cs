using Rentalink.Api.DTOs;
using Rentalink.Api.Models;

namespace Rentalink.Api.Services.Tour;

/// <summary>车内全景的区域、检查项和提示文字（中英），只在这里定义。</summary>
public static class TourRules
{
    /// <summary>AI 判断拍摄位置用的区域，从车头到车尾。</summary>
    public static readonly IReadOnlyDictionary<string, LocalText> Zones = new Dictionary<string, LocalText>
    {
        ["front_seats"] = new("前排", "Front seats"),
        ["second_row"] = new("第二排", "Second row"),
        ["third_row"] = new("第三排", "Third row"),
        ["boot"] = new("后备箱", "Boot")
    };

    /// <summary>车主改位置时可选的区域（按拍摄方法，不从后备箱拍）。</summary>
    public static readonly IReadOnlyList<string> Choosable = ["front_seats", "second_row", "third_row"];

    public static string ZoneLabel(string? zone) => zone is not null && Zones.TryGetValue(zone, out var text) ? text.ToString() : Text.L("车内", "Inside");

    /// <summary>拍摄方法：一次说清，车主照着拍就行。</summary>
    public static readonly IReadOnlyList<LocalText> Guide =
    [
        new("每个车窗拍一段：左右前窗、左右后窗；七座车再从尾门拍两段（第三排）。",
            "Shoot one clip from each window: front left and right, rear left and right; for a 7-seater also two clips through the tailgate (third row)."),
        new("杆子从车窗伸进去，镜头朝左右两边，伸到位后搭在窗框上停住 5 秒。左右两边拍同一排时，尽量把相机伸到这一排的中间、差不多同一个位置。",
            "Push the pole in through the window with the lenses facing left and right, rest it on the window frame and hold still for 5 seconds. When shooting a row from its two sides, get the camera to roughly the same spot in the middle of the row."),
        new("拍摄者会被同一排另一段拍到的真实画面盖掉（不会用 AI 画）。所以同一排左右两边都要拍；尾门的两段，一段站在尾门左边伸杆、一段站在右边，相机放在同一个位置。",
            "The person holding the camera is covered with real footage from the other clip of the same row (nothing is painted in by AI). So shoot both sides of each row; for the two tailgate clips, stand on the left of the opening for one and on the right for the other, with the camera in the same place."),
        new("所有视频一起上传就行，拍的是哪个位置由 AI 自动认出。",
            "Upload all clips together; AI works out where each one was taken.")
    ];

    /// <summary>车内亮度中位数（0–1）低于这个值：太暗，要重拍。</summary>
    public const double TooDark = 0.20;

    /// <summary>低于这个值：可以用，但在漫游里提示「光线偏暗」。</summary>
    public const double LowLight = 0.30;

    /// <summary>几段的拍摄时间相差超过这么久，提示光线可能变了。</summary>
    public static readonly TimeSpan SessionLimit = TimeSpan.FromHours(1);

    /// <summary>处理阶段（存代码，展示时按语言取）。</summary>
    public static readonly IReadOnlyDictionary<string, LocalText> Stages = new Dictionary<string, LocalText>
    {
        ["stitching"] = new("拼接全景、找停稳的片段", "Stitching and finding the steady part"),
        ["reviewing"] = new("AI 判读位置和画面", "AI is checking the position and picture")
    };

    /// <summary>重拍原因（存代码，展示时按语言取）。</summary>
    public static readonly IReadOnlyDictionary<string, LocalText> Messages = new Dictionary<string, LocalText>
    {
        ["not_insv"] = new("需要 Insta360 相机里的原始 .insv 文件（两路鱼眼视频），不要上传导出的 MP4。",
            "Please upload the original .insv file from the Insta360 camera (two fisheye streams), not an exported MP4."),
        ["no_steady"] = new("没有找到停稳的片段。请把杆子搭在窗框上，伸到位后停住 5 秒。",
            "No steady part found. Rest the pole on the window frame and hold still for 5 seconds once it is in place."),
        ["lens_vertical"] = new("镜头朝向不对（朝上或朝下）。请转动杆子，让两个镜头朝左右两边。",
            "The lenses face up or down. Turn the pole so the two lenses face left and right."),
        ["outside"] = new("画面不在车里。请把杆子伸进车里再停住。",
            "The camera isn't inside the car. Push the pole into the car before holding still."),
        ["no_windscreen"] = new("找不到前挡风玻璃，无法确定车头方向。请把杆子再往车里伸一些。",
            "The windscreen can't be found, so the front of the car is unknown. Push the pole further into the car."),
        ["blurry"] = new("画面模糊。请检查镜头是否干净，停稳后再拍。",
            "The picture is blurry. Check the lenses are clean and hold still."),
        ["too_dark"] = new("太暗。请在白天、车停在开阔处拍摄。",
            "Too dark. Shoot in daylight with the car parked in the open.")
    };

    public static string Message(string code) => Messages.TryGetValue(code, out var text) ? text.ToString() : code;

    public static TourProblem Problem(string code) => new(code, Messages[code].Zh);

    /// <summary>机位名称：区域 + 左右（存成 front_seats:left 这样的代码，区域判断不出为 inside）。不是代码的（旧数据），原样显示。</summary>
    public static string NodeLabel(string stored)
    {
        var parts = stored.Split(':');
        if (!Zones.ContainsKey(parts[0]) && parts[0] != "inside")
        {
            return stored;
        }

        var side = parts.Length > 1 ? parts[1] switch
        {
            "left" => Text.L("左侧", " (left)"),
            "right" => Text.L("右侧", " (right)"),
            "middle" => Text.L("中间", " (middle)"),
            _ => ""
        } : "";
        return ZoneLabel(parts[0]) + side;
    }

    /// <summary>补拍的做法：两段相机要在同一个位置，拍摄者换一边站。</summary>
    /// <summary>提醒（给车主页）：文字、要车主做什么、和哪个机位有关（点「查看」直接走过去、转到拍摄者原来的方向）。</summary>
    public static TourWarningDto WarningFor(Car car, string code)
    {
        var parts = code.Split(':');
        var node = parts.Length > 1 ? car.TourNodes.FirstOrDefault(n => n.Id == parts[1]) : null;
        var action = parts[0] switch
        {
            "person_left" or "single_shot" or "unplaced" or "session_gap" => "reshoot",
            "zone_conflict" => "fix",
            _ => "check"
        };
        return new TourWarningDto(Warning(car, code), action, node?.Id, node?.PersonYaw);
    }

    /// <summary>提醒存成「代码:拍摄 id」，展示时转成当前语言的文字。</summary>
    public static string Warning(Car car, string code)
    {
        var parts = code.Split(':');
        var node = parts.Length > 1 ? car.TourNodes.FirstOrDefault(n => n.Id == parts[1]) : null;
        var label = node is null ? Text.L("其中一段", "one clip") : NodeLabel(node.Label);
        return parts[0] switch
        {
            "session_gap" => Text.L(
                $"几段的拍摄时间相差超过 1 小时，光线可能变了。建议在同一时段重拍「{label}」。",
                $"The clips were shot more than an hour apart, so the light may have changed. Consider reshooting \"{label}\" at the same time as the others."),
            "person_left" => Text.L(
                $"「{label}」里的拍摄者没有抹掉：人离镜头太近、占了大半个画面（比如从尾门伸进去、人就站在旁边），补出来会是一大块模糊，所以原样保留。想去掉的话补拍：人站远一点，只把杆子伸进来。",
                $"The person holding the camera is still in \"{label}\": they are too close and fill much of the view (for example at the open tailgate), so painting them out would leave a large blur and it was left as is. To remove them, reshoot standing further back with only the pole reaching in."),
            "erased" => Text.L(
                $"「{label}」：车窗外的拍摄者已自动抹掉，那一块窗外的景色是按周围的画面补出来的（只补窗外的人，车内不改）。点「查看」看一眼。",
                $"\"{label}\": the person outside the window was removed automatically and that bit of the view outside was filled in from its surroundings (only the person is changed, nothing inside the car). Tap \"View\" to check."),
            "patched" => Text.L(
                $"「{label}」：拍摄者用同一排另一段的画面盖住了，边上的窗框、立柱可能有重影。点「查看」看一眼，有重影就补拍（从另一侧再拍一段，相机伸到差不多的位置）。",
                $"\"{label}\": the person holding the camera was covered with the other clip of the row; window frames or pillars at the edge may look doubled. Tap \"View\" to check, and reshoot if they do (another clip from the other side, camera at about the same spot)."),
            "zone_moved" => Text.L(
                $"「{label}」：AI 判的排和别的段对不上（同一排左右两个车窗拍到的内饰几乎一样、每个车窗只有一段），已自动改成「{label}」。不对的话在上面的列表里改位置。",
                $"\"{label}\": the row the AI read didn't fit the other clips (the two windows of a row see nearly the same interior, and each window has one clip), so it was moved to \"{label}\" automatically. If that's wrong, change the position in the list above."),
            "zone_conflict" => Text.L(
                $"「{label}」和同一侧另一段被认成了同一排，但每个车窗只有一段，其中一段应该在相邻那排。AI 分不出是哪段，请在上面的列表里改一下位置。",
                $"\"{label}\" and another clip from the same side were read as the same row, but each window has only one clip, so one of them belongs in the next row. The AI can't tell which; please change the position in the list above."),
            "single_shot" => Text.L(
                $"「{label}」这一排只拍了一段，拍摄者是用周围的画面补的，会有一块模糊。从另一侧再拍一段会更干净。",
                $"\"{label}\" is the only clip of its row, so the person holding the camera was painted over and that patch is blurry. A second clip from the other side would make it clean."),
            "unplaced" => Text.L(
                $"「{label}」和其他位置对不上，它在车里的位置是估的，走过去时可能不连贯。重拍时让它和相邻位置拍到更多相同的东西（比如座椅、车顶）。",
                $"\"{label}\" couldn't be matched with the other clips, so its position is a guess and walking to it may look jumpy. Reshoot it so it shares more of the view (seats, roof) with the clips next to it."),
            _ => code
        };
    }
}
