using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Rentalink.Api.Models;

namespace Rentalink.Api.Services;

/// <summary>
/// 租车申请的规则：提交时的检查（和前端 eligibility.ts 的规则一致，另外对照驾照照片的识别结果）、
/// 认人用的驾照键、给人看的编号，以及按用车记录汇总「是否可靠」。
/// </summary>
public static partial class RequestRules
{
    public static readonly string[] OwnerStatuses = ["accepted", "declined", "completed", "no_show", "cancelled"];
    public static readonly string[] Damages = ["none", "minor", "major"];
    public static readonly string[] Payments = ["ok", "late", "unpaid"];
    public static readonly string[] FineStates = ["none", "paid", "unpaid"];

    public static LocalText StatusText(string status) => status switch
    {
        "draft" => new("未提交", "Not submitted"),
        "new" => new("新申请", "New"),
        "accepted" => new("已接受", "Accepted"),
        "declined" => new("已婉拒", "Declined"),
        "completed" => new("已完成", "Completed"),
        "no_show" => new("没来取车", "No-show"),
        "cancelled" => new("已取消", "Cancelled"),
        "withdrawn" => new("租户已取消", "Withdrawn by the renter"),
        _ => new(status, status)
    };

    public static LocalText LicenceProblem(string code) => code switch
    {
        "not_licence" => new("照片看起来不是驾照。", "The photos don't look like a driver licence."),
        "front_missing" => new("没拍到驾照正面。", "The front of the licence is missing."),
        "back_missing" => new("没拍到驾照背面。", "The back of the licence is missing."),
        "blurry" => new("照片模糊。", "A photo is blurry."),
        "glare" => new("照片反光，有字看不清。", "Glare hides some text."),
        "cropped" => new("证件没拍全。", "Part of the card is cut off."),
        _ => new(code, code)
    };

    /// <summary>认人用：签发地|号码，大写，去掉空格、横线、点。签发地取英文国名的字母。</summary>
    public static string LicenceKey(string country, string number)
    {
        static string Clean(string s) => NonAlnum().Replace(s.ToUpperInvariant(), "");
        var c = Clean(country) switch
        {
            "NZ" or "NEWZEALAND" or "AOTEAROANEWZEALAND" => "NEWZEALAND",
            "CN" or "CHINA" or "PRC" or "PEOPLESREPUBLICOFCHINA" or "中国" or "中华人民共和国" => "CHINA",
            "AU" or "AUS" or "AUSTRALIA" => "AUSTRALIA",
            "UK" or "GB" or "GBR" or "UNITEDKINGDOM" or "GREATBRITAIN" => "UNITEDKINGDOM",
            "US" or "USA" or "UNITEDSTATES" or "UNITEDSTATESOFAMERICA" => "UNITEDSTATES",
            var other => other
        };
        return $"{c}|{Clean(number)}";
    }

    [GeneratedRegex(@"[^\p{L}\p{N}]")]
    private static partial Regex NonAlnum();

    /// <summary>编号：R- 加 5 位（不用 0/O/1/I 这些容易看错的字符）。</summary>
    public static string NewReference()
    {
        const string alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";
        Span<byte> bytes = stackalloc byte[5];
        RandomNumberGenerator.Fill(bytes);
        var sb = new StringBuilder("R-");
        foreach (var b in bytes)
        {
            sb.Append(alphabet[b % alphabet.Length]);
        }

        return sb.ToString();
    }

    public static string NewSecret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();

    private static DateOnly? D(string? s) => DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    public static int AgeOn(DateOnly dob, DateOnly on) => on.Year - dob.Year - (on.Month > dob.Month || (on.Month == dob.Month && on.Day >= dob.Day) ? 0 : 1);

    /// <summary>租期天数：不满 24 小时按 1 天算；还车不晚于取车为 0。</summary>
    public static int HireDays(RentalIntent i)
    {
        if (!DateTime.TryParse($"{i.Start}T{i.StartTime}", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) ||
            !DateTime.TryParse($"{i.End}T{i.EndTime}", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end))
        {
            return 0;
        }

        var hours = (end - start).TotalHours;
        return hours > 0 ? (int)Math.Ceiling(hours / 24) : 0;
    }

    /// <summary>必填项没填的（字段名）。</summary>
    public static List<string> Missing(RentalIntent i)
    {
        var missing = new List<string>();
        void Need(string name, string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                missing.Add(name);
            }
        }

        Need("start", i.Start); Need("startTime", i.StartTime); Need("end", i.End); Need("endTime", i.EndTime);
        Need("hirerName", i.HirerName); Need("hirerAddress", i.HirerAddress); Need("hirerPhone", i.HirerPhone); Need("hirerEmail", i.HirerEmail);
        Need("dob", i.Dob); Need("licenceNo", i.LicenceNo); Need("licenceCountry", i.LicenceCountry); // 持照年数选填（暂时没有真实保单的要求；填了照样检查）
        if (!i.DriverIsHirer)
        {
            Need("driverName", i.DriverName);
        }

        return missing;
    }

    /// <summary>
    /// 检查清单（给车主看，也回给租户）：租期、年龄、驾龄、驾照有效期、英文翻译、人数、路线，
    /// 再对照驾照照片的识别结果：照片有没有问题、号码 / 生日 / 到期日 / 姓名和填的是否一致、驾照是不是英文。
    /// bad 的项租户提交不了（前端也拦），和照片对不上的项是 warn，由车主当面核对。
    /// </summary>
    public static List<RequestCheck> Check(Car car, RentalIntent i, LicenceReading? licence)
    {
        var checks = new List<RequestCheck>();
        void Add(string code, string level, string zh, string en) => checks.Add(new RequestCheck(code, level, new LocalText(zh, en)));

        var days = HireDays(i);
        if (days == 0)
        {
            Add("dates", "bad", "还车时间要晚于取车时间。", "Return must be after pick-up.");
        }
        else if (days < car.MinDays)
        {
            Add("dates", "bad", $"这台车最少租 {car.MinDays} 天。", $"Minimum hire for this car is {car.MinDays} days.");
        }

        var start = D(i.Start);
        var end = D(i.End);
        if (D(i.Dob) is { } dob && start is { } s)
        {
            var age = AgeOn(dob, s);
            if (age >= car.MinAge)
            {
                Add("age", "ok", $"主驾驶人取车时 {age} 岁，满足 {car.MinAge} 岁要求。", $"Main driver will be {age} at pick-up, meets the {car.MinAge}+ requirement.");
            }
            else
            {
                Add("age", "bad", $"主驾驶人取车时 {age} 岁，这台车要求 {car.MinAge} 岁以上。", $"Main driver will be {age} at pick-up; this car needs {car.MinAge}+.");
            }
        }

        if (int.TryParse(i.LicenceYears, out var years))
        {
            if (years >= car.MinLicenceYears)
            {
                Add("years", "ok", $"持照 {years} 年，满足要求。", $"Licence held {years} years, OK.");
            }
            else
            {
                Add("years", "bad", $"这台车要求持照满 {car.MinLicenceYears} 年（填的是 {years} 年）。", $"This car needs a licence held for {car.MinLicenceYears}+ years ({years} given).");
            }
        }

        if (D(i.LicenceExpiry) is { } expiry && end is { } e && expiry < e)
        {
            Add("licence_expiry", "bad", $"驾照 {expiry:yyyy-MM-dd} 到期，在还车前。", $"The licence expires on {expiry:yyyy-MM-dd}, before the return date.");
        }

        if (i.LicenceNotEnglish && !i.HasTranslation)
        {
            Add("english", "bad", "非英文驾照须带 NZTA 认可的英文翻译或国际驾照（IDP）。", "A non-English licence needs an NZTA-approved translation or an International Driving Permit.");
        }

        if (i.Passengers > car.Seats)
        {
            Add("seats", "bad", $"人数超过 {car.Seats} 座。", $"More people than the {car.Seats} seats.");
        }

        if (RouteNorth().IsMatch(i.Route))
        {
            Add("route", "bad", "这台车不可跨岛。", "This car cannot go to the North Island.");
        }

        if (RouteSnow().IsMatch(i.Route) && !car.SnowChains)
        {
            Add("route_snow", "warn", "路线可能遇冰雪，这台车没有配雪链。", "The route may have snow or ice and this car has no snow chains.");
        }

        if (licence is null)
        {
            Add("licence_read", "warn", "驾照照片没有经过 AI 识别，请当面核对驾照原件。", "The licence photos weren't read by the AI; check the licence in person.");
            return checks;
        }

        foreach (var p in licence.Problems)
        {
            var text = LicenceProblem(p);
            Add($"photo_{p}", p == "not_licence" ? "bad" : "warn", "驾照照片：" + text.Zh, "Licence photos: " + text.En);
        }

        if (licence.Number is { } number && !SameNumber(number, i.LicenceNo))
        {
            Add("mismatch_number", "warn", $"填的驾照号码 {i.LicenceNo} 和照片上读出的 {number} 不一样。", $"The licence number given ({i.LicenceNo}) differs from the photo ({number}).");
        }

        if (licence.Dob is { } ld && ld != i.Dob)
        {
            Add("mismatch_dob", "warn", $"填的出生日期 {i.Dob} 和照片上读出的 {ld} 不一样。", $"The date of birth given ({i.Dob}) differs from the photo ({ld}).");
        }

        if (licence.Expiry is { } le && le != i.LicenceExpiry && !string.IsNullOrWhiteSpace(i.LicenceExpiry))
        {
            Add("mismatch_expiry", "warn", $"填的驾照到期日 {i.LicenceExpiry} 和照片上读出的 {le} 不一样。", $"The licence expiry given ({i.LicenceExpiry}) differs from the photo ({le}).");
        }

        if (D(licence.Expiry) is { } photoExpiry && end is { } e2 && photoExpiry < e2)
        {
            Add("licence_expiry_photo", "bad", $"照片上的驾照 {photoExpiry:yyyy-MM-dd} 到期，在还车前。", $"The licence in the photo expires on {photoExpiry:yyyy-MM-dd}, before the return date.");
        }

        var driver = i.DriverIsHirer ? i.HirerName : i.DriverName;
        if (licence.FullName is { } name && !SameName(name, driver))
        {
            Add("mismatch_name", "warn", $"主驾驶人姓名「{driver}」和驾照上的「{name}」对不上。", $"The main driver's name \"{driver}\" doesn't match the licence (\"{name}\").");
        }

        if (!licence.English && licence.TranslationIncluded)
        {
            Add("translation", "ok", $"驾照不是英文，已附英文翻译{(licence.TranslationRef is { } t ? $"（{t}）" : "")}：取车时核对原件和翻译。",
                $"The licence isn't in English; an English translation is attached{(licence.TranslationRef is { } t2 ? $" ({t2})" : "")}. Check both at pick-up.");
        }
        else if (!licence.English && !i.LicenceNotEnglish)
        {
            Add("english_photo", "warn", "照片上的驾照不是英文，租户却没勾「驾照不是英文」：取车时须看 NZTA 认可的英文翻译或国际驾照（IDP）。",
                "The licence in the photo isn't in English but the renter didn't say so: an NZTA-approved translation or IDP is needed at pick-up.");
        }

        if (D(licence.FirstIssued) is { } first && start is { } s2)
        {
            var held = AgeOn(first, s2);
            if (held < car.MinLicenceYears)
            {
                Add("years_photo", "bad", $"驾照上的初次领证日期 {first:yyyy-MM-dd}，取车时持照 {held} 年，不满 {car.MinLicenceYears} 年。",
                    $"The licence shows first issued {first:yyyy-MM-dd}: {held} years at pick-up, under {car.MinLicenceYears}.");
            }
        }

        if (licence.Conditions is { Length: > 0 } conditions)
        {
            Add("conditions", "warn", $"驾照上有条件 / 限制：{conditions}。请确认可以独自驾驶这辆车。", $"Licence conditions: {conditions}. Make sure they allow driving this car unsupervised.");
        }

        return checks;
    }

    [GeneratedRegex("北岛|渡轮|惠灵顿|奥克兰|ferry|wellington|auckland|north island", RegexOptions.IgnoreCase)]
    private static partial Regex RouteNorth();

    [GeneratedRegex("米尔福德|milford|山口|pass|滑雪|雪|ski|snow", RegexOptions.IgnoreCase)]
    private static partial Regex RouteSnow();

    public static bool SameNumber(string a, string b) => NonAlnum().Replace(a.ToUpperInvariant(), "") == NonAlnum().Replace(b.ToUpperInvariant(), "");

    /// <summary>姓名对得上：大小写、标点、先姓后名的顺序都不管，按词比较；一边的词都在另一边里就算对上（中间名可省略）。</summary>
    public static bool SameName(string a, string b)
    {
        static HashSet<string> Words(string s) => s.ToUpperInvariant()
            .Split([' ', ',', '.', '-', '\'', '·'], StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var x = Words(a);
        var y = Words(b);
        if (x.Count == 0 || y.Count == 0)
        {
            return false;
        }

        // 拼音名可能连写（ZHIQI）或分开写（ZHI QI），姓名顺序也可能不同：字母相同就算对上
        static string Letters(string s) => string.Concat(s.ToUpperInvariant().Where(char.IsLetter).Order());
        return x.IsSubsetOf(y) || y.IsSubsetOf(x) || Letters(a) == Letters(b);
    }

    /// <summary>
    /// 可靠程度（按这个租户在本网站所有车主那里的用车记录）：
    /// none 没有记录；bad 有没来取车、严重损坏、欠款或罚单没付，或平均分 2 分及以下；
    /// warn 有晚还、轻微损坏、油不够、不干净、付款拖延，或平均分低于 4；ok 其余。
    /// 返回等级和原因（每类一条，带次数）。
    /// </summary>
    public static (string Level, List<LocalText> Reasons) Reliability(IReadOnlyList<RenterRecord> records)
    {
        var rentals = records.Where(r => r.Kind == "rental").ToList();
        var noShows = records.Count(r => r.Kind == "no_show");
        if (rentals.Count == 0 && noShows == 0)
        {
            return ("none", []);
        }

        var reasons = new List<LocalText>();
        var bad = false;
        var warn = false;
        void Count(int n, bool isBad, string zh, string en)
        {
            if (n == 0)
            {
                return;
            }

            reasons.Add(new LocalText($"{zh} {n} 次", $"{en} ×{n}"));
            bad |= isBad;
            warn |= !isBad;
        }

        Count(noShows, true, "没来取车", "No-show");
        Count(rentals.Count(r => r.Damage == "major"), true, "严重损坏", "Major damage");
        Count(rentals.Count(r => r.Payment == "unpaid"), true, "欠款", "Unpaid");
        Count(rentals.Count(r => r.Fines == "unpaid"), true, "罚单 / 过路费没付", "Unpaid fines or tolls");
        Count(rentals.Count(r => r.OnTime == false), false, "晚还车", "Late return");
        Count(rentals.Count(r => r.Damage == "minor"), false, "轻微损坏", "Minor damage");
        Count(rentals.Count(r => r.FuelOk == false), false, "油没加够", "Fuel short");
        Count(rentals.Count(r => r.CleanOk == false), false, "还车不干净", "Returned dirty");
        Count(rentals.Count(r => r.Payment == "late"), false, "付款拖延", "Paid late");

        var rated = rentals.Where(r => r.Rating is not null).Select(r => r.Rating!.Value).ToList();
        if (rated.Count > 0)
        {
            var avg = rated.Average();
            reasons.Insert(0, new LocalText($"平均 {avg:0.#} 分（{rated.Count} 次评分）", $"Average {avg:0.#} / 5 ({rated.Count} ratings)"));
            bad |= avg <= 2;
            warn |= avg < 4;
        }

        reasons.Insert(0, new LocalText($"租过 {rentals.Count} 次", $"{rentals.Count} rentals"));
        return (bad ? "bad" : warn ? "warn" : "ok", reasons);
    }

    public static LocalText ReliabilityText(string level) => level switch
    {
        "ok" => new("可靠", "Reliable"),
        "warn" => new("一般，有过小问题", "Some minor issues"),
        "bad" => new("注意，有过严重问题", "Caution: serious issues"),
        _ => new("没有记录", "No history")
    };
}
