using Microsoft.EntityFrameworkCore;
using Rentalink.Api.Data;
using Rentalink.Api.DTOs;
using Rentalink.Api.Models;
using Rentalink.Api.Services.Recognition;
using Rentalink.Api.Services.Tour;

namespace Rentalink.Api.Services;

/// <summary>实体 → 接口返回的结构，以及文件的访问地址。地址格式只在这里定义。</summary>
public sealed class CarPresenter(RentalinkDbContext db)
{
    public static string PhotoUrl(CarPhoto photo) => photo.HandoverId is Guid handover
        ? $"/api/handovers/{handover}/photos/{photo.Id}/file"
        : $"/api/cars/{photo.CarId}/photos/{photo.Id}/file";

    public static string DocumentUrl(CarDocument document) => $"/api/owner/documents/{document.Id}/file";

    public static CarPhotoDto Photo(CarPhoto photo) => new(
        photo.Id,
        photo.Stage,
        photo.Angle,
        PhotoAngles.Find(photo.Angle)?.Label.ToString() ?? photo.Angle,
        PhotoUrl(photo),
        photo.Verdict,
        photo.Reason?.ToString(),
        Readable(photo.Readings),
        photo.CreatedAt);

    public static DocumentDto Document(CarDocument document) => new(
        document.Id,
        document.Kind,
        document.Status,
        Readable(document.Fields),
        document.Error?.ToString(),
        DocumentUrl(document),
        document.CreatedAt,
        document.ConfirmedAt);

    /// <summary>
    /// AI 按识别时的语言写「没有警告灯」（无 / none）；按看的人的语言显示。其他读数（数字、日期、车牌）不用换。
    /// </summary>
    public static Dictionary<string, string?> Readable(Dictionary<string, string?> values)
    {
        if (values.GetValueOrDefault("warnings") is not string warnings
            || warnings.Trim().ToLowerInvariant() is not ("无" or "没有" or "none" or "no" or "n/a"))
        {
            return values;
        }

        return new Dictionary<string, string?>(values) { ["warnings"] = Text.L("无", "None") };
    }

    /// <summary>机位名称按当前语言生成。旧数据没有位置时按 0 处理。</summary>
    public static TourNodeDto Node(Car car, TourNode node) => new(
        node.Id,
        TourRules.NodeLabel(node.Label),
        $"/api/cars/{car.Id}/tour/{node.Id}?v={car.TourVersion}",
        node.Depth is null ? null : $"/api/cars/{car.Id}/tour/{node.Id}/depth?v={car.TourVersion}",
        node.Position is { Length: 3 } p ? p : [0, 0, 0],
        node.LowLight,
        node.PersonYaw);

    public static List<ComplianceItemDto> Compliance(Car car, User owner) =>
        Services.Compliance.Check(car, owner).Select(i => new ComplianceItemDto(i.Key, i.Label, i.State, i.Expiry, i.Detail)).ToList();

    /// <summary>每个角度最新的一张，按角度顺序。</summary>
    public static List<CarPhoto> Latest(IEnumerable<CarPhoto> photos)
    {
        var order = PhotoAngles.All.Select(a => a.Key).ToList();
        return photos
            .GroupBy(p => p.Angle)
            .Select(g => g.OrderByDescending(p => p.CreatedAt).First())
            .OrderBy(p => order.IndexOf(p.Angle))
            .ToList();
    }

    public async Task<List<CarPhoto>> ListingPhotosAsync(string carId, CancellationToken cancellationToken) =>
        Latest(await db.CarPhotos.Where(p => p.CarId == carId && p.Stage == "listing").ToListAsync(cancellationToken));

    public static CarDto Car(Car car, IEnumerable<CarPhoto> listingPhotos)
    {
        var owner = car.Owner;
        var insurance = car.Insurance;
        return new CarDto(
            car.Id, car.Name, car.Make, car.Model, car.Year, car.Plate, car.Type, car.Seats, car.Bags, car.Fuel,
            car.Transmission, car.Drive, car.Color, En(car.ColorNameEn, car.ColorName), car.DailyRate, car.MinDays, car.MinAge, car.MinLicenceYears,
            new TextPairDto(car.KmIncludedZh, car.KmIncludedEn), car.ExtraKmRate, En(car.FuelRuleEn, car.FuelRule), car.Bond, car.FreeCancelDays,
            car.Pickups.Select(p => new PlaceDto(p.Zh, p.En, p.Fee)).ToList(),
            car.Returns.Select(p => new PlaceDto(p.Zh, p.En, p.Fee)).ToList(),
            En(car.RulesEn, car.Rules), car.SnowChains, car.Roadside,
            insurance is null
                ? null
                : new InsuranceDto(
                    insurance.Insurer, insurance.PolicyRef, En(insurance.CoverTypeEn, insurance.CoverType), insurance.CoversHire,
                    En(insurance.CoverEn, insurance.Cover), insurance.Excess, Text.English ? insurance.ExtraExcessEn : insurance.ExtraExcess,
                    insurance.ExtraExcessEn, En(insurance.DriversEn, insurance.Drivers), En(insurance.ExclusionsEn, insurance.Exclusions),
                    insurance.Expiry,
                    car.PolicyPath?.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) == true ? $"/api/cars/{car.Id}/policy" : null,
                    new PolicyPagesDto(insurance.Pages.Use, insurance.Pages.Excess, insurance.Pages.Drivers, insurance.Pages.Exclusions)),
            listingPhotos.Where(p => p.Angle != "dashboard").Select(Photo).ToList(),
            car.TourNodes.Select(n => Node(car, n)).ToList(),
            car.TourVersion,
            Spin(car),
            new OwnerDto(owner.Name, owner.FullName, owner.TradingName, owner.TslNumber, owner.Address, owner.Phone, owner.Email),
            new CarPapersDto(car.RegoExpiry, car.WofExpiry, car.OdometerKm, car.OdometerReadOn, owner.TslExpiry, car.FitnessType));
    }

    public static CarInputDto Input(Car car) => new()
    {
        Name = car.Name,
        Type = car.Type,
        Seats = car.Seats,
        Bags = car.Bags,
        Fuel = car.Fuel,
        Transmission = car.Transmission,
        Drive = car.Drive,
        Color = car.Color,
        Year = car.Year,
        DailyRate = car.DailyRate,
        MinDays = car.MinDays,
        MinAge = car.MinAge,
        MinLicenceYears = car.MinLicenceYears,
        KmIncludedZh = car.KmIncludedZh,
        KmIncludedEn = car.KmIncludedEn,
        ExtraKmRate = car.ExtraKmRate,
        FuelRule = car.FuelRule,
        Bond = car.Bond,
        FreeCancelDays = car.FreeCancelDays,
        Pickups = car.Pickups.Select(p => new PlaceDto(p.Zh, p.En, p.Fee)).ToList(),
        Returns = car.Returns.Select(p => new PlaceDto(p.Zh, p.En, p.Fee)).ToList(),
        Rules = car.Rules,
        RulesEn = car.RulesEn,
        FuelRuleEn = car.FuelRuleEn,
        SnowChains = car.SnowChains,
        Roadside = car.Roadside,
        Listed = car.Listed
    };

    /// <summary>英文页面用英文；英文为空时退回中文。</summary>
    private static string En(string en, string zh) => Text.English && !string.IsNullOrWhiteSpace(en) ? en : zh;

    private static List<string> En(List<string> en, List<string> zh) => Text.English && en.Count > 0 ? en : zh;

    public static TourCaptureDto Capture(TourCapture capture) => new(
        capture.Id,
        capture.FileName,
        capture.Status,
        capture.Stage is string stage && TourRules.Stages.TryGetValue(stage, out var text) ? text.ToString() : capture.Stage,
        capture.Verdict,
        capture.Verdict == "pass" ? TourRules.ZoneLabel(capture.Zone) : null,
        capture.Verdict == "pass" ? capture.Zone : null,
        capture.Problems.Select(p => new TourProblemDto(p.Code, TourRules.Message(p.Code))).ToList(),
        capture.CapturedAt,
        capture.Error?.ToString(),
        capture.CreatedAt);

    public static SpinDto? Spin(Car car) => car.SpinVersion > 0
        ? new SpinDto(car.SpinVersion, car.SpinFrames, car.SpinWidth, car.SpinHeight, car.SpinDragLeftNext)
        : null;

    public static SpinStateDto SpinState(Car car) => new(
        Spin(car),
        car.SpinBuilding,
        car.SpinWarnings.Select(Rentalink.Api.Services.Spin.SpinRules.Warning).ToList(),
        car.SpinError?.ToString(),
        Rentalink.Api.Services.Spin.SpinRules.Guide(),
        Rentalink.Api.Services.Spin.SpinRules.MinFrames,
        Rentalink.Api.Services.Spin.SpinRules.MaxFrames);

    public static TourStateDto Tour(Car car, IReadOnlyList<TourCapture> captures, bool aiEnabled) => new(
        captures.Select(Capture).ToList(),
        TourRules.Guide.Select(g => g.ToString()).ToList(),
        car.TourNodes.Select(n => Node(car, n)).ToList(),
        car.TourVersion,
        car.TourWarnings.Select(w => TourRules.WarningFor(car, w)).ToList(),
        captures.Any(c => c.Status is "queued" or "processing"),
        car.TourBuilding,
        car.TourError?.ToString(),
        aiEnabled,
        TourRules.Choosable.Select(z => new OptionDto(z, TourRules.ZoneLabel(z))).ToList());
}
