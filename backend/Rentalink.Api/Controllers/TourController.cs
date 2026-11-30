using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rentalink.Api.Data;
using Rentalink.Api.DTOs;
using Rentalink.Api.Models;
using Rentalink.Api.Services;
using Rentalink.Api.Services.Recognition;
using Rentalink.Api.Services.Tour;

namespace Rentalink.Api.Controllers;

/// <summary>
/// 车内全景：车主上传任意多段 Insta360 原始视频（每个车窗一段）。后台逐段处理，AI 认出每段拍的是哪个位置；
/// 所有段处理完后自动生成可以在车里走动的漫游。删掉一段或再加一段，漫游会重新生成。
/// </summary>
[ApiController]
[Route("api/owner/cars/{carId}/tour")]
public class TourController(
    RentalinkDbContext db,
    OwnedCars owned,
    AppFileStore files,
    TourQueue queue,
    TourProcessing processing,
    IVisionModel model) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<TourStateDto>> Get(string carId, CancellationToken cancellationToken)
    {
        var car = await owned.FindAsync(carId, cancellationToken);
        if (car is null)
        {
            return NotFound();
        }

        var captures = await db.TourCaptures.Where(c => c.CarId == carId).OrderBy(c => c.CreatedAt).ToListAsync(cancellationToken);
        return CarPresenter.Tour(car, captures, model.Enabled);
    }

    [HttpPost]
    [RequestSizeLimit(AppFileStore.VideoLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = AppFileStore.VideoLimit)]
    public async Task<ActionResult<TourStateDto>> Upload(string carId, IFormFile? file, CancellationToken cancellationToken)
    {
        var car = await owned.FindAsync(carId, cancellationToken);
        if (car is null)
        {
            return NotFound();
        }

        if (!model.Enabled)
        {
            return this.Invalid(Text.L("车内全景需要 AI 判断拍摄位置和车头方向，请先配置 AI 密钥（Recognition__ApiKey）。", "Interior panoramas need AI to work out where each clip was taken and where the front of the car is. Please set the AI key (Recognition__ApiKey) first."));
        }

        if (file is null || file.Length < 1)
        {
            return this.Invalid(Text.L("请选择视频文件。", "Please choose a video file."));
        }

        if (!Path.GetExtension(file.FileName).Equals(".insv", StringComparison.OrdinalIgnoreCase))
        {
            return this.Invalid(TourRules.Message("not_insv"));
        }

        var capture = new TourCapture
        {
            Id = Guid.NewGuid(),
            CarId = carId,
            FileName = Path.GetFileName(file.FileName),
            Status = "queued",
            CreatedAt = DateTimeOffset.UtcNow
        };
        await using (var stream = file.OpenReadStream())
        {
            await files.SaveAsync(TourProcessing.SourcePath(capture), stream, cancellationToken);
        }

        db.TourCaptures.Add(capture);
        await db.SaveChangesAsync(cancellationToken);
        queue.Enqueue(capture.Id);
        return await Get(carId, cancellationToken);
    }

    /// <summary>AI 认错位置时车主改正（比如把第三排认成第二排），改完重新生成漫游。</summary>
    [HttpPut("{captureId:guid}/zone")]
    public async Task<ActionResult<TourStateDto>> SetZone(string carId, Guid captureId, TourZoneDto body, CancellationToken cancellationToken)
    {
        var car = await owned.FindAsync(carId, cancellationToken);
        var capture = await db.TourCaptures.FirstOrDefaultAsync(c => c.Id == captureId && c.CarId == carId, cancellationToken);
        if (car is null || capture is null)
        {
            return NotFound();
        }

        if (!TourRules.Choosable.Contains(body.Zone))
        {
            return this.Invalid(Text.L("位置只能是前排、第二排或第三排。", "The position must be front seats, second row or third row."));
        }

        if (capture.Verdict != "pass")
        {
            return this.Conflict(Text.L("这一段还没处理完或需要重拍，不能改位置。", "This clip hasn't finished processing or needs a retake, so its position can't be changed."));
        }

        if (capture.Zone != body.Zone)
        {
            capture.Zone = body.Zone;
            capture.ZoneByOwner = true;
            await db.SaveChangesAsync(cancellationToken);
            await processing.RequestBuildAsync(carId, cancellationToken);
        }

        return await Get(carId, cancellationToken);
    }

    [HttpDelete("{captureId:guid}")]
    public async Task<ActionResult<TourStateDto>> Delete(string carId, Guid captureId, CancellationToken cancellationToken)
    {
        var car = await owned.FindAsync(carId, cancellationToken);
        var capture = await db.TourCaptures.FirstOrDefaultAsync(c => c.Id == captureId && c.CarId == carId, cancellationToken);
        if (car is null || capture is null)
        {
            return NotFound();
        }

        if (capture.Status == "processing")
        {
            return this.Conflict(Text.L("这一段正在处理，请等处理完再删除。", "This clip is being processed. Please wait until it finishes before deleting it."));
        }

        db.TourCaptures.Remove(capture);
        await db.SaveChangesAsync(cancellationToken);
        files.DeleteFolder(TourProcessing.CaptureFolder(capture));
        await processing.RequestBuildAsync(carId, cancellationToken);
        return await Get(carId, cancellationToken);
    }
}
