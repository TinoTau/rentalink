using System.Globalization;
using Rentalink.Api.Models;
using Rentalink.Api.Services;

namespace Rentalink.Api.Services.Recognition;

/// <summary>字段类型决定前端用什么输入框、确认时怎么解析。lines：一行一条的列表。</summary>
public enum FieldType
{
    Text,
    Date,
    Int,
    Money,
    Bool,
    Lines
}

/// <summary>Needed：这份资料就是为了这一项（没读出来时要车主重拍或手动填写，确认时不能空着）。</summary>
public sealed record DocumentField(string Key, LocalText Label, FieldType Type, string Hint, bool Needed = false);

/// <summary>
/// 一种登记资料：拍什么、AI 读哪些字段、确认后写到哪里。资料种类只在这里定义。
/// scope：car（每辆车一份）或 owner（车主本人一份，例如 TSL）。
/// Clues：只让 AI 读、不给车主看的线索（整数或照抄的原文），由 <see cref="DocumentReader.Derive"/> 推出字段值。
/// 用在 AI 直接读不准、但读旁边的东西很准的地方（例如 COF 打孔遮住的年份：读孔两边印的数字）。
/// </summary>
public sealed record DocumentKind(
    string Key,
    LocalText Label,
    string Scope,
    bool Required,
    bool AcceptsPdf,
    LocalText ShootingTip,
    string Prompt,
    IReadOnlyList<DocumentField> Fields,
    IReadOnlyList<DocumentField>? Clues = null);

public static class DocumentKinds
{
    public static readonly IReadOnlyList<DocumentKind> All =
    [
        new("rego", new("Rego 标签", "Rego label"), "car", true, false,
            new("拍前挡风玻璃内侧的 Rego（Licence）标签，正对标签、不要反光。车牌号、品牌型号和到期日都从这里读。",
                "Shoot the rego (licence) label inside the windscreen, straight on and without glare. The plate, make, model and expiry are read from it."),
            "A New Zealand vehicle licence (rego) label from the windscreen.",
            [
                new("plate", new("车牌号", "Plate"), FieldType.Text, "registration plate, uppercase, no spaces", true),
                new("make", new("品牌", "Make"), FieldType.Text, "vehicle make, e.g. Toyota"),
                new("model", new("车型", "Model"), FieldType.Text, "vehicle model if printed"),
                new("regoExpiry", new("Rego 到期日", "Rego expiry"), FieldType.Date, "licence expiry date", true)
            ]),
        new("wof", new("WOF / COF 标签", "WOF / COF label"), "car", true, false,
            new("拍前挡风玻璃上的 WOF 标签（出租车多数是 COF），正对标签、避开反光，打孔的月份和年份要拍清楚。",
                "Shoot the WOF label on the windscreen (most rental cars have a COF), straight on and without glare, so the punched month and year are clear."),
            "A New Zealand Warrant of Fitness (WoF) or Certificate of Fitness (CoF) label from the windscreen. Its expiry is marked by PUNCHED HOLES: "
            + "one hole through a month circle (1-12) and one hole through a year box. The hole usually removes the printed number, so report what is printed NEXT to each hole.",
            [
                new("certificate", new("证书类型", "Certificate"), FieldType.Text,
                    "COF if the label says \"Certificate of Fitness\", WOF if it says \"Warrant of Fitness\"; answer exactly COF or WOF"),
                new("wofExpiry", new("WOF / COF 到期日", "WOF / COF expiry"), FieldType.Date, "an expiry date printed or handwritten on the label, if any (not the punched holes)", true),
                new("plate", new("车牌号", "Plate"), FieldType.Text, "registration plate if printed")
            ],
            [
                new("monthBeforeHole", new("", ""), FieldType.Int, "the month number printed just before the punched month circle (e.g. 3 if the hole sits between 3 and 5); null if the hole is on 1"),
                new("monthAfterHole", new("", ""), FieldType.Int, "the month number printed just after the punched month circle; null if the hole is on 12"),
                new("yearBeforeHole", new("", ""), FieldType.Int, "the two-digit year printed in the box just before (left of) the punched year box; null if none"),
                new("yearAfterHole", new("", ""), FieldType.Int, "the two-digit year printed in the box just after (right of) the punched year box; null if none")
            ]),
        new("ruc", new("RUC 标签（柴油车）", "RUC label (diesel)"), "car", false, false,
            new("柴油车才需要：拍 RUC 标签，看清「有效到多少公里」。", "Diesel cars only: shoot the RUC label so the \"valid until\" distance is readable."),
            "A New Zealand Road User Charges (RUC) licence label.",
            [
                new("rucUntilKm", new("RUC 有效到（公里）", "RUC valid until (km)"), FieldType.Int, "the distance (odometer km) the RUC licence is valid until")
            ]),
        new("dashboard", new("仪表盘", "Dashboard"), "car", true, false,
            new("点火（不用启动），拍仪表盘：里程、油量、警告灯都要拍进去。", "Turn the ignition on (no need to start the engine) and shoot the dashboard with the odometer, fuel and warning lights."),
            "A car instrument cluster / dashboard.",
            [
                new("odometerKm", new("当前里程（公里）", "Odometer (km)"), FieldType.Int, "total odometer (ODO) in km, not the trip meter or the range", true),
                new("warnings", new("亮着的警告灯", "Warning lights on"), FieldType.Text, "short names of warning lights that are clearly lit, comma separated, e.g. 手刹, 安全带 (in the language requested), or none")
            ]),
        new("service", new("保养贴纸", "Service sticker"), "car", false, false,
            new("拍前挡风玻璃上的「下次保养」贴纸（Next service due），正对、避开反光。手写的数字常常看不清，读不出来时可以手动填写。",
                "Shoot the \"Next service due\" sticker on the windscreen, straight on and without glare. Handwriting is often hard to read; you can type it in if needed."),
            "A service reminder sticker on the windscreen (\"Next service due\"): the date and the distance at which the next service is due. Handwritten numbers are common, "
            + "dates are often written DD.MM.YY. The distance box may be labelled MILES, but in New Zealand it is the odometer reading in km; copy the number.",
            [
                new("nextServiceDate", new("下次保养日期", "Next service date"), FieldType.Date, "next service due date, if it is printed (not handwritten)", true),
                new("nextServiceKm", new("下次保养里程（公里）", "Next service at (km)"), FieldType.Int, "odometer reading at which the next service is due, digits only", true)
            ],
            [
                new("dateAsWritten", new("", ""), FieldType.Text, "the handwritten date on the sticker, copied exactly as written character by character (e.g. 10-07-27); ? for a character you cannot read")
            ]),
        new("door_placard", new("车门贴纸 / 铭牌", "Door placard"), "car", false, false,
            new("打开驾驶座车门，拍门框上的贴纸或铭牌（胎压、座位数、出厂年月）。", "Open the driver's door and shoot the placard on the door frame (tyre pressure, seats, build date)."),
            "A tyre placard or compliance plate on the car's door frame.",
            [
                new("seats", new("座位数", "Seats"), FieldType.Int, "seating capacity"),
                new("tyrePressure", new("胎压", "Tyre pressure"), FieldType.Text, "recommended tyre pressures, short"),
                new("year", new("出厂年份", "Year built"), FieldType.Int, "year of manufacture if printed")
            ]),
        new("policy", new("保单", "Insurance policy"), "car", true, true,
            new("上传保单 PDF（最好是保险公司发的原件），或逐页拍照。必须是承保出租用途的商业租赁险。",
                "Upload the policy PDF (ideally the insurer's original) or photograph it page by page. It must be commercial rental cover that covers hire."),
            "A car insurance policy and/or schedule. Summarise it for renters of this car, in both Chinese and English where asked.",
            [
                new("insurer", new("保险公司", "Insurer"), FieldType.Text, "insurer name"),
                new("policyRef", new("保单号", "Policy number"), FieldType.Text, "policy number"),
                new("coverType", new("险种", "Cover type (Chinese)"), FieldType.Text, "type of cover, in Chinese, e.g. 商业租赁综合险"),
                new("coverTypeEn", new("险种（英文）", "Cover type"), FieldType.Text, "type of cover, in English, e.g. Commercial rental comprehensive"),
                new("coversHire", new("承保出租用途", "Covers hire"), FieldType.Bool, "true only if the policy covers the car being rented / hired out for reward"),
                new("cover", new("保障内容", "What's covered (Chinese)"), FieldType.Text, "what is covered and third-party limit, one line in Chinese"),
                new("coverEn", new("保障内容（英文）", "What's covered"), FieldType.Text, "what is covered and third-party limit, one line in English"),
                new("excess", new("基本免赔额（NZD）", "Standard excess (NZD)"), FieldType.Money, "standard excess per claim, number only"),
                new("extraExcess", new("附加免赔", "Extra excess (Chinese)"), FieldType.Text, "extra excess conditions in Chinese, e.g. 25 岁以下另加 $1,000; null if none"),
                new("extraExcessEn", new("附加免赔（英文）", "Extra excess"), FieldType.Text, "same extra excess in short English, e.g. Driver under 25: +$1,000; null if none"),
                new("drivers", new("驾驶人要求", "Driver requirements (Chinese)"), FieldType.Text, "driver age / licence requirements in Chinese"),
                new("driversEn", new("驾驶人要求（英文）", "Driver requirements"), FieldType.Text, "driver age / licence requirements in English"),
                new("exclusions", new("主要除外责任", "Main exclusions (Chinese)"), FieldType.Lines, "main exclusions renters must know, in Chinese, one per line"),
                new("exclusionsEn", new("主要除外责任（英文）", "Main exclusions"), FieldType.Lines, "the same exclusions in English, one per line, same order"),
                new("policyExpiry", new("保单到期日", "Policy expiry"), FieldType.Date, "policy period end date"),
                new("pageUse", new("页码：承保用途", "Page: permitted use"), FieldType.Int, "PDF page number describing permitted use"),
                new("pageExcess", new("页码：免赔额", "Page: excess"), FieldType.Int, "PDF page number with the excess"),
                new("pageDrivers", new("页码：驾驶人", "Page: drivers"), FieldType.Int, "PDF page number with driver requirements"),
                new("pageExclusions", new("页码：除外责任", "Page: exclusions"), FieldType.Int, "PDF page number with exclusions")
            ]),
        new("tsl", new("TSL 证书", "TSL certificate"), "owner", true, true,
            new("拍或上传 NZTA 发的 Transport Service Licence（租赁）证书。", "Shoot or upload the rental Transport Service Licence certificate from NZTA."),
            "A New Zealand Transport Service Licence (TSL) certificate.",
            [
                new("tslNumber", new("TSL 编号", "TSL number"), FieldType.Text, "licence number", true),
                new("holderName", new("持证人", "Holder"), FieldType.Text, "licence holder name"),
                new("tslExpiry", new("到期日", "Expiry"), FieldType.Date, "expiry date if shown")
            ])
    ];

    public static DocumentKind? Find(string key) => All.FirstOrDefault(kind => kind.Key == key);

    /// <summary>车主确认的字段 → 车辆或车主资料。字段格式不对时返回错误，不写入。</summary>
    /// <summary>证书类型规范成 COF / WOF（车主手动改时可能写全称或小写）；认不出为 null。</summary>
    public static string? FitnessType(string? text)
    {
        var t = (text ?? "").Trim().ToUpperInvariant();
        return t.Contains("COF") || t.Contains("CERTIFICATE") ? "COF" : t.Contains("WOF") || t.Contains("WARRANT") ? "WOF" : null;
    }

    public static string? Apply(DocumentKind kind, IReadOnlyDictionary<string, string?> fields, Car? car, User owner)
    {
        var values = new FieldValues(kind, fields);
        if (values.Error is not null)
        {
            return values.Error;
        }

        var empty = kind.Fields.Where(f => f.Needed && string.IsNullOrWhiteSpace(fields.GetValueOrDefault(f.Key))).Select(f => f.Label.ToString()).ToList();
        if (empty.Count > 0)
        {
            return Text.L($"请填写：{string.Join("、", empty)}（读不出来时可以重新拍一张上传）。",
                $"Please fill in: {string.Join(", ", empty)} (or upload a clearer photo).");
        }

        switch (kind.Key)
        {
            case "rego":
                car!.Plate = values.Text("plate")?.ToUpperInvariant().Replace(" ", "") ?? car.Plate;
                car.Make = values.Text("make") ?? car.Make;
                car.Model = values.Text("model") ?? car.Model;
                car.RegoExpiry = values.Date("regoExpiry");
                if (string.IsNullOrWhiteSpace(car.Name))
                {
                    car.Name = $"{car.Make} {car.Model}".Trim();
                }

                break;
            case "wof":
                car!.WofExpiry = values.Date("wofExpiry");
                car.FitnessType = FitnessType(values.Raw("certificate")) ?? car.FitnessType;
                break;
            case "ruc":
                car!.RucUntilKm = values.Int("rucUntilKm");
                break;
            case "dashboard":
                car!.OdometerKm = values.Int("odometerKm") ?? car.OdometerKm;
                car.OdometerReadOn = BusinessDate.Today;
                break;
            case "service":
                car!.NextServiceDate = values.Date("nextServiceDate");
                car.NextServiceKm = values.Int("nextServiceKm");
                break;
            case "door_placard":
                car!.Seats = values.Int("seats") ?? car.Seats;
                car.TyrePressure = values.Text("tyrePressure") ?? car.TyrePressure;
                car.Year = values.Int("year") ?? car.Year;
                break;
            case "policy":
                var pages = car!.Insurance?.Pages ?? new PolicyPages(1, 1, 1, 1);
                car.Insurance = new InsuranceInfo
                {
                    Insurer = values.Text("insurer") ?? "",
                    PolicyRef = values.Text("policyRef") ?? "",
                    CoverType = values.Text("coverType") ?? "",
                    CoverTypeEn = values.Text("coverTypeEn") ?? "",
                    CoversHire = values.Bool("coversHire") ?? false,
                    Cover = values.Text("cover") ?? "",
                    CoverEn = values.Text("coverEn") ?? "",
                    Excess = values.Money("excess") ?? 0,
                    ExtraExcess = values.Text("extraExcess"),
                    ExtraExcessEn = values.Text("extraExcessEn"),
                    Drivers = values.Text("drivers") ?? "",
                    DriversEn = values.Text("driversEn") ?? "",
                    Exclusions = values.Lines("exclusions"),
                    ExclusionsEn = values.Lines("exclusionsEn"),
                    Expiry = values.Date("policyExpiry"),
                    Pages = new PolicyPages(
                        values.Int("pageUse") ?? pages.Use,
                        values.Int("pageExcess") ?? pages.Excess,
                        values.Int("pageDrivers") ?? pages.Drivers,
                        values.Int("pageExclusions") ?? pages.Exclusions)
                };
                break;
            case "tsl":
                owner.TslNumber = values.Text("tslNumber") ?? owner.TslNumber;
                owner.TslExpiry = values.Date("tslExpiry");
                break;
        }

        return null;
    }

    /// <summary>按字段类型解析车主确认的值。空白一律视为没填。</summary>
    private sealed class FieldValues
    {
        private readonly IReadOnlyDictionary<string, string?> _fields;

        public FieldValues(DocumentKind kind, IReadOnlyDictionary<string, string?> fields)
        {
            _fields = fields;
            foreach (var field in kind.Fields)
            {
                var raw = Raw(field.Key);
                if (raw is null)
                {
                    continue;
                }

                var ok = field.Type switch
                {
                    FieldType.Date => DateOnly.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
                    FieldType.Int => int.TryParse(raw.Replace(",", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
                    FieldType.Money => decimal.TryParse(raw.Replace(",", "").TrimStart('$'), NumberStyles.Number, CultureInfo.InvariantCulture, out _),
                    FieldType.Bool => raw is "true" or "false",
                    _ => true
                };
                if (!ok)
                {
                    Error = Services.Text.L($"「{field.Label}」格式不对：{raw}", $"\"{field.Label}\" has the wrong format: {raw}");
                    return;
                }
            }
        }

        public string? Error { get; }

        public string? Raw(string key) =>
            _fields.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

        public string? Text(string key) => Raw(key);

        public DateOnly? Date(string key) => Raw(key) is string raw ? DateOnly.ParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture) : null;

        public int? Int(string key) => Raw(key) is string raw ? int.Parse(raw.Replace(",", ""), CultureInfo.InvariantCulture) : null;

        public decimal? Money(string key) =>
            Raw(key) is string raw ? decimal.Parse(raw.Replace(",", "").TrimStart('$'), CultureInfo.InvariantCulture) : null;

        public bool? Bool(string key) => Raw(key) is string raw ? raw == "true" : null;

        public List<string> Lines(string key) =>
            Raw(key)?.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList() ?? [];
    }
}
