using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rentalink.Api.Data;
using Rentalink.Api.DTOs;
using Rentalink.Api.Models;
using Rentalink.Api.Services;
using Rentalink.Api.Services.Recognition;

namespace Rentalink.Api.Controllers;

/// <summary>
/// 交接拍照：车主当面建一次交接，把链接给租户；取车、还车各拍一组（8 个外观角度 + 仪表盘）。
/// 拿到链接就能拍照和查看，租户不登录。照片只用于记录状态，车况由双方当面确认。
/// </summary>
[ApiController]
public class HandoversController(RentalinkDbContext db, OwnedCars owned, PhotoIntake photos, AppFileStore files, IVisionModel model) : ControllerBase
{
    public static readonly string[] Stages = ["pickup", "return"];

    [HttpPost("api/owner/cars/{carId}/handovers")]
    public async Task<ActionResult<HandoverDto>> Create(string carId, NewHandoverDto request, CancellationToken cancellationToken)
    {
        var car = await owned.FindAsync(carId, cancellationToken);
        if (car is null)
        {
            return NotFound();
        }

        var renter = request.RenterName.Trim();
        if (renter.Length is < 1 or > 100)
        {
            return this.Invalid(Text.L("请填写租户姓名（100 字以内）。", "Please enter the renter's name (up to 100 characters)."));
        }

        var handover = new Handover { Id = Guid.NewGuid(), CarId = car.Id, Car = car, RenterName = renter, CreatedAt = DateTimeOffset.UtcNow };
        db.Handovers.Add(handover);
        await db.SaveChangesAsync(cancellationToken);
        return Present(handover, []);
    }

    [HttpGet("api/owner/cars/{carId}/handovers")]
    public async Task<ActionResult<List<HandoverDto>>> List(string carId, CancellationToken cancellationToken)
    {
        var car = await owned.FindAsync(carId, cancellationToken);
        if (car is null)
        {
            return NotFound();
        }

        var handovers = await db.Handovers.Include(h => h.Car).Where(h => h.CarId == carId).OrderByDescending(h => h.CreatedAt).ToListAsync(cancellationToken);
        var ids = handovers.Select(h => h.Id).ToList();
        var all = await db.CarPhotos.Where(p => p.HandoverId != null && ids.Contains(p.HandoverId.Value)).ToListAsync(cancellationToken);
        return handovers.Select(h => Present(h, all.Where(p => p.HandoverId == h.Id).ToList())).ToList();
    }

    [AllowAnonymous]
    [HttpGet("api/handovers/{handoverId:guid}")]
    public async Task<ActionResult<HandoverDto>> Get(Guid handoverId, CancellationToken cancellationToken)
    {
        var handover = await db.Handovers.Include(h => h.Car).FirstOrDefaultAsync(h => h.Id == handoverId, cancellationToken);
        if (handover is null)
        {
            return NotFound();
        }

        return Present(handover, await db.CarPhotos.Where(p => p.HandoverId == handoverId).ToListAsync(cancellationToken));
    }

    [AllowAnonymous]
    [HttpPost("api/handovers/{handoverId:guid}/photos/{stage}/{angle}")]
    public async Task<ActionResult<CarPhotoDto>> Upload(Guid handoverId, string stage, string angle, IFormFile? file, CancellationToken cancellationToken)
    {
        var handover = await db.Handovers.Include(h => h.Car).FirstOrDefaultAsync(h => h.Id == handoverId, cancellationToken);
        if (handover is null || !Stages.Contains(stage))
        {
            return NotFound();
        }

        var (photo, error) = await photos.SaveAsync(handover.Car, handover, stage, angle, file, cancellationToken);
        return error is null ? CarPresenter.Photo(photo!) : this.Invalid(error);
    }

    /// <summary>
    /// 交接时双方当面确认油量：AI 读的是参考（指针读数常差一格），点对的那一格就改过来，并记下已确认。
    /// 只能改仪表盘照片。
    /// </summary>
    [AllowAnonymous]
    [HttpPut("api/handovers/{handoverId:guid}/photos/{photoId:guid}/fuel")]
    public async Task<ActionResult<CarPhotoDto>> ConfirmFuel(Guid handoverId, Guid photoId, FuelDto body, CancellationToken cancellationToken)
    {
        var photo = await db.CarPhotos.FirstOrDefaultAsync(p => p.Id == photoId && p.HandoverId == handoverId, cancellationToken);
        if (photo is null || photo.Angle != "dashboard")
        {
            return NotFound();
        }

        if (body.Eighths is < 0 or > 8)
        {
            return this.Invalid(Text.L("油量是 0 到 8 格。", "Fuel is 0 to 8 eighths."));
        }

        photo.Readings = new Dictionary<string, string?>(photo.Readings)
        {
            ["fuelEighths"] = body.Eighths.ToString(),
            ["fuel"] = PhotoChecker.Fuel(body.Eighths),
            ["fuelConfirmed"] = "true"
        };
        await db.SaveChangesAsync(cancellationToken);
        return CarPresenter.Photo(photo);
    }

    [AllowAnonymous]
    [HttpGet("api/handovers/{handoverId:guid}/photos/{photoId:guid}/file")]
    public async Task<IActionResult> PhotoFile(Guid handoverId, Guid photoId, CancellationToken cancellationToken)
    {
        var photo = await db.CarPhotos.FirstOrDefaultAsync(p => p.Id == photoId && p.HandoverId == handoverId, cancellationToken);
        return this.StoredFile(files, photo?.FilePath, "private, max-age=31536000, immutable");
    }

    private HandoverDto Present(Handover handover, List<CarPhoto> all) => new(
        handover.Id,
        handover.CarId,
        handover.Car.Name,
        handover.Car.Plate,
        handover.Car.Type,
        handover.RenterName,
        handover.CreatedAt,
        CarPresenter.Latest(all.Where(p => p.Stage == "pickup")).Select(CarPresenter.Photo).ToList(),
        CarPresenter.Latest(all.Where(p => p.Stage == "return")).Select(CarPresenter.Photo).ToList(),
        PhotoAngles.ForStage("pickup").Select(a => new PhotoAngleDto(a.Key, a.Label.ToString(), a.Tip.ToString())).ToList(),
        model.Enabled);
}
