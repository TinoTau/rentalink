using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rentalink.Api.Data;
using Rentalink.Api.DTOs;
using Rentalink.Api.Models;
using Rentalink.Api.Services;
using Rentalink.Api.Services.Recognition;

namespace Rentalink.Api.Controllers;

/// <summary>车主管理自己的车：车辆信息、登记资料（拍照 + AI 识别 + 确认）、登记外观照片。</summary>
[ApiController]
[Route("api/owner")]
public partial class OwnerCarsController(
    RentalinkDbContext db,
    AuthSession session,
    OwnedCars owned,
    CarPresenter presenter,
    DocumentIntake documents,
    PhotoIntake photos,
    AppFileStore files,
    CarTranslator translator,
    IVisionModel model) : ControllerBase
{
    [HttpGet("guide")]
    public ActionResult<RegistrationGuideDto> Guide() => new RegistrationGuideDto(
        DocumentKinds.All.Select(k => new DocumentKindDto(
            k.Key, k.Label.ToString(), k.Scope, k.Required, k.AcceptsPdf, k.ShootingTip.ToString(),
            k.Fields.Select(f => new DocumentFieldDto(f.Key, f.Label.ToString(), f.Type.ToString().ToLowerInvariant(), f.Needed)).ToList())).ToList(),
        PhotoAngles.All.Select(a => new PhotoAngleDto(a.Key, a.Label.ToString(), a.Tip.ToString())).ToList(),
        model.Enabled);

    [HttpGet("cars")]
    public async Task<ActionResult<List<OwnerCarSummaryDto>>> List(CancellationToken cancellationToken)
    {
        var cars = await db.Cars.Include(c => c.Owner).Where(c => c.OwnerId == session.UserId).OrderBy(c => c.CreatedAt).ToListAsync(cancellationToken);
        var ids = cars.Select(c => c.Id).ToList();
        var photos = await db.CarPhotos.Where(p => ids.Contains(p.CarId) && p.Stage == "listing" && p.HandoverId == null)
            .OrderBy(p => p.CreatedAt).ToListAsync(cancellationToken);
        return cars.Select(c =>
        {
            var mine = photos.Where(p => p.CarId == c.Id).ToList();
            var cover = mine.FirstOrDefault(p => p.Angle == "front") ?? mine.FirstOrDefault();
            return new OwnerCarSummaryDto(c.Id, c.Name, c.Plate, c.Listed, Compliance.Visible(c, c.Owner), CarPresenter.Compliance(c, c.Owner),
                cover is null ? null : CarPresenter.PhotoUrl(cover), mine.Select(p => p.Angle).Distinct().Count(), c.TourNodes.Count);
        }).ToList();
    }

    [HttpPost("cars")]
    public async Task<ActionResult<OwnerCarDto>> Create(NewCarDto request, CancellationToken cancellationToken)
    {
        var id = request.Id.Trim().ToLowerInvariant();
        if (!CarIdPattern().IsMatch(id))
        {
            return this.Invalid(Text.L("短名只能用小写字母、数字和连字符，2 到 40 个字符，例如 vellfire。", "The short name can only use lowercase letters, digits and hyphens, 2–40 characters, e.g. vellfire."));
        }

        if (await db.Cars.AnyAsync(c => c.Id == id, cancellationToken))
        {
            return this.Invalid(Text.L("这个短名已经被用了，换一个。", "That short name is taken. Please choose another."));
        }

        var owner = await session.GetUserAsync(cancellationToken);
        db.Cars.Add(new Car { Id = id, OwnerId = owner!.Id, Name = request.Name.Trim(), CreatedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(cancellationToken);
        return await Get(id, cancellationToken);
    }

    [HttpGet("cars/{carId}")]
    public async Task<ActionResult<OwnerCarDto>> Get(string carId, CancellationToken cancellationToken)
    {
        var car = await owned.FindAsync(carId, cancellationToken);
        return car is null ? NotFound() : await PresentAsync(car, cancellationToken);
    }

    [HttpPut("cars/{carId}")]
    public async Task<ActionResult<OwnerCarDto>> Update(string carId, CarInputDto request, CancellationToken cancellationToken)
    {
        var car = await owned.FindAsync(carId, cancellationToken);
        if (car is null)
        {
            return NotFound();
        }

        if (request.Name.Trim().Length is < 1 or > 100)
        {
            return this.Invalid(Text.L("车名 1 到 100 字。", "Car name must be 1–100 characters."));
        }

        if (request.Seats is < 2 or > 12 || request.DailyRate < 0 || request.MinDays < 1)
        {
            return this.Invalid(Text.L("座位数、日租金或最少天数不对。", "Check the seats, daily rate and minimum days."));
        }

        if (request.Listed && request.Pickups.Count == 0)
        {
            return this.Invalid(Text.L("上架前请至少填一个取车地点。", "Add at least one pick-up location before listing."));
        }

        car.Name = request.Name.Trim();
        car.Type = request.Type;
        car.Seats = request.Seats;
        car.Bags = request.Bags;
        car.Fuel = request.Fuel.Trim();
        car.Transmission = request.Transmission.Trim();
        car.Drive = request.Drive.Trim();
        car.Color = request.Color;
        car.Year = request.Year;
        car.DailyRate = request.DailyRate;
        car.MinDays = request.MinDays;
        car.MinAge = request.MinAge;
        car.MinLicenceYears = request.MinLicenceYears;
        car.KmIncludedZh = request.KmIncludedZh.Trim();
        car.KmIncludedEn = request.KmIncludedEn.Trim();
        car.ExtraKmRate = request.ExtraKmRate;
        car.FuelRule = request.FuelRule.Trim();
        car.Bond = request.Bond;
        car.FreeCancelDays = request.FreeCancelDays;
        car.Pickups = request.Pickups.Select(p => new Place(p.Zh.Trim(), p.En.Trim(), p.Fee)).ToList();
        car.Returns = request.Returns.Select(p => new Place(p.Zh.Trim(), p.En.Trim(), p.Fee)).ToList();
        car.Rules = request.Rules.Select(r => r.Trim()).Where(r => r.Length > 0).ToList();
        car.RulesEn = request.RulesEn.Select(r => r.Trim()).Where(r => r.Length > 0).ToList();
        car.FuelRuleEn = request.FuelRuleEn.Trim();
        car.SnowChains = request.SnowChains;
        car.Roadside = request.Roadside.Trim();
        car.Listed = request.Listed;
        await db.SaveChangesAsync(cancellationToken);
        return await PresentAsync(car, cancellationToken);
    }

    /// <summary>
    /// 车主点「翻译成英文」：把表单里用中文填的规则、油费规则、包含里程、地点补上英文，返回补好的表单，不保存。
    /// </summary>
    [HttpPost("cars/{carId}/translate")]
    public async Task<ActionResult<CarInputDto>> Translate(string carId, CarInputDto request, CancellationToken cancellationToken)
    {
        if (await owned.FindAsync(carId, cancellationToken) is null)
        {
            return NotFound();
        }

        if (!model.Enabled)
        {
            return this.Invalid(Text.L("还没有配置 AI 密钥，不能自动翻译，请自己填写英文。", "No AI key is set, so automatic translation isn't available. Please fill in the English yourself."));
        }

        try
        {
            return await translator.TranslateAsync(request, cancellationToken);
        }
        catch (VisionModelException exception)
        {
            return this.Invalid(Text.L($"翻译失败：{exception.Message}", $"Translation failed: {exception.Message}"));
        }
    }

    // ---------- 登记资料 ----------

    /// <summary>车辆资料（Rego、WOF、RUC、仪表盘、车门贴纸、保单）：上传后 AI 读出字段，待车主确认。</summary>
    [HttpPost("cars/{carId}/documents/{kind}")]
    public async Task<ActionResult<DocumentDto>> UploadCarDocument(string carId, string kind, IFormFile? file, CancellationToken cancellationToken)
    {
        var car = await owned.FindAsync(carId, cancellationToken);
        var definition = DocumentKinds.Find(kind);
        if (car is null || definition is null || definition.Scope != "car")
        {
            return NotFound();
        }

        var (document, error) = await documents.SaveAsync(car.Owner, car, definition, file, cancellationToken);
        return error is null ? CarPresenter.Document(document!) : this.Invalid(error);
    }

    /// <summary>车主本人的资料（TSL 证书）。</summary>
    [HttpPost("documents/{kind}")]
    public async Task<ActionResult<DocumentDto>> UploadOwnerDocument(string kind, IFormFile? file, CancellationToken cancellationToken)
    {
        var owner = await session.GetUserAsync(cancellationToken);
        var definition = DocumentKinds.Find(kind);
        if (owner is null || definition is null || definition.Scope != "owner")
        {
            return NotFound();
        }

        var (document, error) = await documents.SaveAsync(owner, null, definition, file, cancellationToken);
        return error is null ? CarPresenter.Document(document!) : this.Invalid(error);
    }

    /// <summary>车主本人的资料，每种最新一次。</summary>
    [HttpGet("documents")]
    public async Task<ActionResult<List<DocumentDto>>> OwnerDocuments(CancellationToken cancellationToken)
    {
        var all = await db.CarDocuments.Where(d => d.OwnerId == session.UserId && d.CarId == null).ToListAsync(cancellationToken);
        return LatestDocuments(all).Select(CarPresenter.Document).ToList();
    }

    [HttpPut("documents/{documentId:guid}/confirm")]
    public async Task<ActionResult<DocumentDto>> Confirm(Guid documentId, ConfirmDocumentDto request, CancellationToken cancellationToken)
    {
        var document = await db.CarDocuments.FirstOrDefaultAsync(d => d.Id == documentId && d.OwnerId == session.UserId, cancellationToken);
        if (document is null)
        {
            return NotFound();
        }

        var owner = await session.GetUserAsync(cancellationToken);
        var car = document.CarId is null ? null : await owned.FindAsync(document.CarId, cancellationToken);
        var error = await documents.ConfirmAsync(document, car, owner!, request.Fields, cancellationToken);
        return error is null ? CarPresenter.Document(document) : this.Invalid(error);
    }

    [HttpGet("documents/{documentId:guid}/file")]
    public async Task<IActionResult> DocumentFile(Guid documentId, CancellationToken cancellationToken)
    {
        var document = await db.CarDocuments.FirstOrDefaultAsync(d => d.Id == documentId && d.OwnerId == session.UserId, cancellationToken);
        return this.StoredFile(files, document?.FilePath, "private, max-age=86400");
    }

    // ---------- 登记外观照片 ----------

    [HttpPost("cars/{carId}/photos/{angle}")]
    public async Task<ActionResult<CarPhotoDto>> UploadPhoto(string carId, string angle, IFormFile? file, CancellationToken cancellationToken)
    {
        var car = await owned.FindAsync(carId, cancellationToken);
        if (car is null)
        {
            return NotFound();
        }

        var (photo, error) = await photos.SaveAsync(car, null, "listing", angle, file, cancellationToken);
        return error is null ? CarPresenter.Photo(photo!) : this.Invalid(error);
    }

    private async Task<OwnerCarDto> PresentAsync(Car car, CancellationToken cancellationToken)
    {
        var listing = await presenter.ListingPhotosAsync(car.Id, cancellationToken);
        var docs = await db.CarDocuments.Where(d => d.CarId == car.Id).ToListAsync(cancellationToken);
        return new OwnerCarDto(
            CarPresenter.Car(car, listing),
            CarPresenter.Input(car),
            car.Listed,
            Compliance.Visible(car, car.Owner),
            CarPresenter.Compliance(car, car.Owner),
            LatestDocuments(docs).Select(CarPresenter.Document).ToList(),
            listing.Select(CarPresenter.Photo).ToList());
    }

    private static IEnumerable<CarDocument> LatestDocuments(IEnumerable<CarDocument> documents) =>
        documents.GroupBy(d => d.Kind).Select(g => g.OrderByDescending(d => d.CreatedAt).First())
            .OrderBy(d => DocumentKinds.All.ToList().FindIndex(k => k.Key == d.Kind));

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{1,39}$")]
    private static partial Regex CarIdPattern();
}
