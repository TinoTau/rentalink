using Microsoft.EntityFrameworkCore;
using Rentalink.Api.Models;
using Rentalink.Api.Services;

namespace Rentalink.Api.Data;

/// <summary>
/// 演示数据：车主 tino（密码 Passw0rd!）和两台真实的车，照片、证照、车内全景来自 test-assets/samples/。
/// alphard（MQN586）和 vellfire（QYS203）：外观 8 张、Rego / COF / 仪表盘 / 保养贴纸照片、车内全景都是实拍，车辆信息按证照填写。
/// 租金 $150/天、押金两天租金；保险是模拟的（虚构的保险公司，保单 PDF 标了 SIMULATED），有了真实保单再换。
/// 车主本人资料从 test-assets/private/owner.json 读（不提交，仓库是公开的）；没有时用占位。
/// 运行 <c>dotnet run -- --seed-demo</c>：清空数据库和 App_Data/files 后重新写入。
/// </summary>
public static class DemoDataSeeder
{
    public const string Password = "Passw0rd!";

    public static async Task ResetAsync(RentalinkDbContext db, AppFileStore files, IWebHostEnvironment env, TextWriter log)
    {
        var samples = Path.GetFullPath(Path.Combine(env.ContentRootPath, "../../test-assets/samples"));
        if (!Directory.Exists(samples))
        {
            throw new DirectoryNotFoundException($"找不到示例素材目录：{samples}");
        }

        await db.Database.ExecuteSqlRawAsync("TRUNCATE renter_records, rental_requests, renter_licences, renters, tour_captures, car_photos, handovers, car_documents, cars, users CASCADE");
        files.DeleteFolder("files");

        var today = BusinessDate.Today;
        User Owner(string username, string name, string fullName, string tsl, string address, string phone, string email) => new()
        {
            Id = Guid.NewGuid(),
            Username = username,
            PasswordHash = PasswordHashing.Hash(Password),
            Name = name,
            FullName = fullName,
            TslNumber = tsl,
            Address = address,
            Phone = phone,
            Email = email,
            CreatedAt = DateTimeOffset.UtcNow
        };

        // 车主本人资料（全名、电话、邮箱、地址、TSL、取还车地址）在 test-assets/private/owner.json：
        // 仓库是公开的，这个目录不提交；没有这个文件时（例如别人克隆仓库）用占位
        var me = PrivateOwner.Load(Path.Combine(samples, "..", "private"));
        var tino = Owner("tino", me.Name, me.FullName, me.TslNumber, me.Address, me.Phone, me.Email);
        db.Users.Add(tino);
        await DemoTslAsync(db, files, me, tino);

        var home = new Place(me.Pickup.Zh, me.Pickup.En, 0);
        var pages = new PolicyPages(2, 4, 5, 7);

        Car Car(string id, User owner, Action<Car> fill)
        {
            var car = new Car
            {
                Id = id,
                OwnerId = owner.Id,
                Owner = owner,
                Listed = true,
                CreatedAt = DateTimeOffset.UtcNow
            };
            fill(car);
            return car;
        }

        // 保险是模拟的（还没有真实保单）：虚构的保险公司，按新西兰商业自驾租赁险的常见条款填写，保单 PDF 每页都标了 SIMULATED
        InsuranceInfo Insurance(string policyRef) => new()
        {
            Insurer = "Sample Insurer Ltd (SIMULATED)", PolicyRef = policyRef,
            CoverType = "商业租赁综合险（模拟）", CoverTypeEn = "Commercial rental comprehensive (simulated)", CoversHire = true,
            Cover = "车损（按市值）、盗抢、第三方责任 $20,000,000", CoverEn = "Damage (market value), theft, third-party liability $20,000,000",
            Excess = 3000,
            ExtraExcess = "25 岁以下另加 $1,000", ExtraExcessEn = "Driver under 25: +$1,000",
            Drivers = "21 岁以上；持正式驾照满 2 年；海外驾照需附英文翻译或国际驾照", DriversEn = "21+; full licence held 2+ years; overseas licences need an English translation or IDP",
            Exclusions = ["未封闭道路（碎石路），以及 Skippers Road 等指定道路", "海滩、河床", "渡轮运输期间", "租约上没登记的驾驶人", "酒驾、药驾"],
            ExclusionsEn = ["Unsealed (gravel) roads, and named roads such as Skippers Road", "Beaches and riverbeds", "While on a ferry", "Drivers not recorded on the rental agreement", "Drink or drug driving"],
            Expiry = new DateOnly(2027, 9, 30), Pages = pages
        };

        // 两台车共用的租车条件（车主 2026-11-30 确认）：$150/天，押金两天租金，最少 3 天，提前 7 天免费取消，
        // 公里数不限，满油取还，冬天不提供雪链；取还车都在车主家（5 Lyall Place）；道路救援用 AA
        void Terms(Car car)
        {
            (car.DailyRate, car.MinDays, car.MinAge, car.MinLicenceYears, car.FreeCancelDays) = (150, 3, 21, 2, 7);
            car.Bond = car.DailyRate * 2;
            car.SnowChains = false;
            car.FuelRule = "满油取、满油还；未加满按 $3.50/L 补";
            car.FuelRuleEn = "Full to full; missing fuel charged at $3.50/L";
            car.Pickups = [home];
            car.Returns = [home];
            car.Rules = ["不可吸烟", "不可带宠物", "不可坐渡轮去北岛", "不走碎石路"];
            car.RulesEn = ["No smoking", "No pets", "No ferry to the North Island", "No gravel roads"];
            car.Roadside = "AA Roadside Assistance 0800 500 222 (mobile *222), 24/7";
        }

        var cars = new[]
        {
            Car("alphard", tino, car =>
            {
                // 按证照：Rego 标签（2010 TOYOTA ALPHARD，MQN586，到期 2027-01-06）、COF 标签（打孔 4 月 / 27 年）、
                // 仪表盘（ODO 263,114 km，2026-11-29）、车尾 V6 标、外观照片（珍珠白）、车内（第二排独立座椅 → 7 座）
                (car.Name, car.Make, car.Model, car.Year, car.Plate, car.Type) = ("Toyota Alphard", "Toyota", "Alphard V6", 2010, "MQN586", "MPV");
                (car.Seats, car.Bags, car.Fuel, car.Transmission, car.Drive, car.Color, car.ColorName) = (7, 4, "汽油", "自动", "两驱", "#f1eee4", "珍珠白");
                car.ColorNameEn = "Pearl white";
                car.RegoExpiry = new DateOnly(2027, 1, 6);
                car.WofExpiry = new DateOnly(2027, 4, 30);
                car.FitnessType = "COF";
                car.OdometerKm = 263_114;
                car.OdometerReadOn = new DateOnly(2026, 11, 29);
                Terms(car);
                car.Insurance = Insurance("SIM-2026-0001");
            }),
            Car("vellfire", tino, car =>
            {
                // 按证照（2026-11-30 实拍，全部用网站接口识别过）：Rego 标签（2008 TOYOTA VELLFIRE，QYS203，到期 2027-06-23，G = 汽油）、
                // COF 标签（打孔 4 月 / 27 年）、仪表盘（ODO 155,298 km）、外观 8 张（珍珠白）；
                // 车内漫游：2026-11-29 拍的 5 段视频（007–011）经网站自动生成的结果，见 tour/tour.json（第二排独立座椅 → 7 座）
                (car.Name, car.Make, car.Model, car.Year, car.Plate, car.Type) = ("Toyota Vellfire", "Toyota", "Vellfire 2.4", 2008, "QYS203", "MPV");
                (car.Seats, car.Bags, car.Fuel, car.Transmission, car.Drive, car.Color, car.ColorName) = (7, 4, "汽油", "自动", "两驱", "#f2f2f0", "珍珠白");
                car.ColorNameEn = "Pearl white";
                car.RegoExpiry = new DateOnly(2027, 6, 23);
                car.WofExpiry = new DateOnly(2027, 4, 30);
                car.FitnessType = "COF";
                car.OdometerKm = 155_298;
                car.OdometerReadOn = new DateOnly(2026, 11, 30);
                Terms(car);
                car.Insurance = Insurance("SIM-2026-0002");
            })
        };
        db.Cars.AddRange(cars);

        foreach (var car in cars)
        {
            var folder = Path.Combine(samples, car.Id);
            // 模拟保单：有本机版（写了车主真名，test-assets/private/policies/）就用本机版
            var privatePolicy = Path.Combine(samples, "..", "private", "policies", $"{car.Id}.pdf");
            car.PolicyPath = await Copy(files, File.Exists(privatePolicy) ? privatePolicy : Path.Combine(folder, "policy.pdf"), $"files/cars/{car.Id}/docs/policy-simulated.pdf");
            db.CarDocuments.Add(PolicyDocument(car));
            // 实拍的车：photos/<角度>.jpg（8 个角度）；示例车：正面、侧面、背面三张示意图
            var shots = Directory.Exists(Path.Combine(folder, "photos"))
                ? Directory.GetFiles(Path.Combine(folder, "photos"), "*.jpg").Select(f => (Path.Combine("photos", Path.GetFileName(f)), Path.GetFileNameWithoutExtension(f))).ToArray()
                : [("photo-front.jpg", "front"), ("photo-side.jpg", "left"), ("photo-rear.jpg", "rear")];
            foreach (var (file, angle) in shots)
            {
                var photo = new CarPhoto
                {
                    Id = Guid.NewGuid(), CarId = car.Id, Stage = "listing", Angle = angle, Verdict = "pass", CreatedAt = DateTimeOffset.UtcNow
                };
                photo.FilePath = await Copy(files, Path.Combine(folder, file), $"files/cars/{car.Id}/photos/{photo.Id:N}.jpg");
                db.CarPhotos.Add(photo);
            }

            await DemoDocumentsAsync(db, files, folder, car);
            (car.TourNodes, car.TourWarnings) = await DemoTourAsync(files, folder, car.Id);
            car.TourVersion = 1;
        }

        await db.SaveChangesAsync();
        log.WriteLine($"已写入演示数据：车主 tino（密码 {Password}），车辆 {string.Join("、", cars.Select(c => c.Id))}。");
    }

    /// <summary>车主的 TSL 证书（test-assets/private/tsl.pdf）：登记为已确认的车主资料。</summary>
    private static async Task DemoTslAsync(RentalinkDbContext db, AppFileStore files, PrivateOwner me, User owner)
    {
        if (me.TslPdf is null)
        {
            return;
        }

        var document = new CarDocument
        {
            Id = Guid.NewGuid(), OwnerId = owner.Id, CarId = null, Kind = "tsl", Status = "confirmed",
            Fields = new() { ["tslNumber"] = me.TslNumber, ["holderName"] = me.FullName.ToUpperInvariant(), ["tslExpiry"] = null },
            CreatedAt = DateTimeOffset.UtcNow, ConfirmedAt = DateTimeOffset.UtcNow
        };
        document.FilePath = await Copy(files, me.TslPdf, $"files/owners/{owner.Id:N}/docs/{document.Id:N}.pdf");
        db.CarDocuments.Add(document);
    }

    /// <summary>
    /// 车主本人资料（test-assets/private/owner.json，不提交）。没有这个文件时用占位，这样公开的仓库里没有个人信息。
    /// </summary>
    private sealed record PrivateOwner(string Name, string FullName, string Email, string Phone, string Address, string TslNumber, PrivatePlace Pickup, string? TslPdf)
    {
        private static readonly PrivateOwner Placeholder = new(
            "Tino", "Owner (placeholder)", "owner@example.com", "021 000 0000", "Christchurch (placeholder)", "SAMPLE-0000000",
            new PrivatePlace("基督城", "Christchurch"), null);

        public static PrivateOwner Load(string folder)
        {
            var file = Path.Combine(folder, "owner.json");
            if (!File.Exists(file))
            {
                return Placeholder;
            }

            using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file));
            var root = json.RootElement;
            string Get(string key, string fallback) => root.TryGetProperty(key, out var v) && v.GetString() is { Length: > 0 } s ? s : fallback;
            var pickup = root.TryGetProperty("pickup", out var p)
                ? new PrivatePlace(p.GetProperty("zh").GetString()!, p.GetProperty("en").GetString()!)
                : Placeholder.Pickup;
            var tsl = Path.Combine(folder, "tsl.pdf");
            return new PrivateOwner(
                Get("name", Placeholder.Name), Get("fullName", Placeholder.FullName), Get("email", Placeholder.Email), Get("phone", Placeholder.Phone),
                Get("address", Placeholder.Address), Get("tslNumber", Placeholder.TslNumber), pickup, File.Exists(tsl) ? tsl : null);
        }
    }

    private sealed record PrivatePlace(string Zh, string En);

    /// <summary>
    /// 实拍车的登记资料照片（docs/）：Rego、COF、仪表盘已核对；保养贴纸上手写的日期和里程看不清，
    /// 留在「AI 已读、待车主核对」状态，演示看不清时怎么提示。读数是用网站接口实际识别出来的。
    /// </summary>
    /// <summary>保养贴纸看不清时的说明（和 DocumentReader.Explain 生成的一样，中英两份）。</summary>
    internal static readonly LocalText ServiceNote = new(
        "看不太清，已按最可能的读数填上，请对照实物核对：下次保养日期、下次保养里程（公里）。",
        "Hard to read, so the most likely reading has been filled in. Please check against the real thing: Next service date, Next service at (km).");

    /// <summary>模拟保单的说明。</summary>
    internal static readonly LocalText SimulatedPolicyNote = new(
        "模拟数据：还没有真实保单，保险公司和保单号都是虚构的。",
        "Simulated data: there is no real policy yet; the insurer and policy number are made up.");

    private static readonly Dictionary<string, (string Kind, Dictionary<string, string?> Fields, bool Confirmed, LocalText? Note)[]> DemoReadings = new()
    {
        ["alphard"] =
        [
            ("rego", new() { ["plate"] = "MQN586", ["make"] = "Toyota", ["model"] = "Alphard", ["regoExpiry"] = "2027-01-06" }, true, null),
            ("wof", new() { ["certificate"] = "COF", ["wofExpiry"] = "2027-04-30", ["plate"] = null }, true, null),
            ("dashboard", new() { ["odometerKm"] = "263114", ["warnings"] = "无" }, true, null),
            ("service", new() { ["nextServiceDate"] = "2027-09-10", ["nextServiceKm"] = "265000" }, false,
                ServiceNote)
        ],
        ["vellfire"] =
        [
            ("rego", new() { ["plate"] = "QYS203", ["make"] = "Toyota", ["model"] = "Vellfire", ["regoExpiry"] = "2027-06-23" }, true, null),
            ("wof", new() { ["certificate"] = "COF", ["wofExpiry"] = "2027-04-30", ["plate"] = null }, true, null),
            ("dashboard", new() { ["odometerKm"] = "155298", ["warnings"] = "无" }, true, null),
            ("service", new() { ["nextServiceDate"] = "2027-07-10", ["nextServiceKm"] = "158000" }, false,
                ServiceNote)
        ]
    };

    /// <summary>
    /// 模拟保单也存成一份「已确认」的保单资料（和车主上传 PDF、AI 读完再确认的结果一样），车主页的保单卡片才有内容、能打开 PDF。
    /// 字段由 car.Insurance 反推，确认时按同一套规则写回 car.Insurance，两边一致。
    /// </summary>
    private static CarDocument PolicyDocument(Car car)
    {
        var i = car.Insurance!;
        return new CarDocument
        {
            Id = Guid.NewGuid(), OwnerId = car.OwnerId, CarId = car.Id, Kind = "policy", Status = "confirmed",
            FilePath = car.PolicyPath!, CreatedAt = DateTimeOffset.UtcNow, ConfirmedAt = DateTimeOffset.UtcNow,
            Error = SimulatedPolicyNote,
            Fields = new()
            {
                ["insurer"] = i.Insurer, ["policyRef"] = i.PolicyRef,
                ["coverType"] = i.CoverType, ["coverTypeEn"] = i.CoverTypeEn,
                ["coversHire"] = i.CoversHire ? "true" : "false",
                ["cover"] = i.Cover, ["coverEn"] = i.CoverEn,
                ["excess"] = i.Excess.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["extraExcess"] = i.ExtraExcess, ["extraExcessEn"] = i.ExtraExcessEn,
                ["drivers"] = i.Drivers, ["driversEn"] = i.DriversEn,
                ["exclusions"] = string.Join('\n', i.Exclusions), ["exclusionsEn"] = string.Join('\n', i.ExclusionsEn),
                ["policyExpiry"] = i.Expiry?.ToString("yyyy-MM-dd"),
                ["pageUse"] = i.Pages.Use.ToString(), ["pageExcess"] = i.Pages.Excess.ToString(),
                ["pageDrivers"] = i.Pages.Drivers.ToString(), ["pageExclusions"] = i.Pages.Exclusions.ToString()
            }
        };
    }

    private static async Task DemoDocumentsAsync(RentalinkDbContext db, AppFileStore files, string folder, Car car)
    {
        var docs = Path.Combine(folder, "docs");
        if (!Directory.Exists(docs))
        {
            return;
        }

        if (!DemoReadings.TryGetValue(car.Id, out var readings))
        {
            return;
        }

        foreach (var (kind, fields, confirmed, note) in readings)
        {
            var file = Path.Combine(docs, $"{kind}.jpg");
            if (!File.Exists(file))
            {
                continue;
            }

            var document = new CarDocument
            {
                Id = Guid.NewGuid(), OwnerId = car.OwnerId, CarId = car.Id, Kind = kind, Fields = fields, Error = note,
                Status = confirmed ? "confirmed" : "recognized", CreatedAt = DateTimeOffset.UtcNow, ConfirmedAt = confirmed ? DateTimeOffset.UtcNow : null
            };
            document.FilePath = await Copy(files, file, $"files/cars/{car.Id}/docs/{document.Id:N}.jpg");
            db.CarDocuments.Add(document);
        }
    }

    /// <summary>
    /// 示例漫游。folder/tour/tour.json 存在时用它（实拍、已生成好的机位：全景 + 深度 + 位置）；
    /// 否则用渲染的示意全景（不是实拍，没有深度）：前排一个机位，有后排图的再加一个。
    /// tour.json 的 warnings（patched / person_left，「代码:机位 id」）原样带上，车主页显示要看一眼或补拍的地方。
    /// </summary>
    private static async Task<(List<TourNode>, List<string>)> DemoTourAsync(AppFileStore files, string folder, string carId)
    {
        var published = $"files/cars/{carId}/tour/published";
        var manifest = Path.Combine(folder, "tour", "tour.json");
        if (File.Exists(manifest))
        {
            var nodes = new List<TourNode>();
            using var json = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(manifest));
            foreach (var n in json.RootElement.GetProperty("nodes").EnumerateArray())
            {
                var id = n.GetProperty("id").GetString()!;
                var image = await Copy(files, Path.Combine(folder, "tour", n.GetProperty("file").GetString()!), $"{published}/{id}-v1.jpg");
                var depth = await Copy(files, Path.Combine(folder, "tour", n.GetProperty("depth").GetString()!), $"{published}/{id}-v1-depth.png");
                var position = n.GetProperty("position").EnumerateArray().Select(v => v.GetDouble()).ToArray();
                double? personYaw = n.TryGetProperty("personYaw", out var y) && y.ValueKind == System.Text.Json.JsonValueKind.Number ? y.GetDouble() : null;
                nodes.Add(new TourNode(id, n.GetProperty("label").GetString()!, image, depth, position, false, personYaw));
            }

            var warnings = json.RootElement.TryGetProperty("warnings", out var w)
                ? w.EnumerateArray().Select(x => x.GetString()!).ToList()
                : [];
            return (nodes, warnings);
        }

        if (!File.Exists(Path.Combine(folder, "pano-front.jpg")))
        {
            return ([], []); // 还没拍车内：车辆页不显示车内漫游
        }

        var result = new List<TourNode>
        {
            new("front", "front_seats", await Copy(files, Path.Combine(folder, "pano-front.jpg"), $"{published}/front-v1.jpg"), null, [0, 0, 0], false)
        };
        if (File.Exists(Path.Combine(folder, "pano-rear.jpg")))
        {
            result.Add(new TourNode("rear", "second_row", await Copy(files, Path.Combine(folder, "pano-rear.jpg"), $"{published}/rear-v1.jpg"), null, [0, 0, -2], false));
        }

        return (result, []);
    }

    private static async Task<string> Copy(AppFileStore files, string source, string relative)
    {
        await using var stream = File.OpenRead(source);
        return await files.SaveAsync(relative, stream, CancellationToken.None);
    }
}
