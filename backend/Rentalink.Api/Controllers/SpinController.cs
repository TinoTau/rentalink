using Microsoft.AspNetCore.Mvc;
using Rentalink.Api.Data;
using Rentalink.Api.DTOs;
using Rentalink.Api.Services;
using Rentalink.Api.Services.Spin;

namespace Rentalink.Api.Controllers;

/// <summary>
/// 车外 360：车主绕车一圈拍视频，浏览器在本地按时间均匀抽帧（视频本身不上传，几百 MB 的视频也没关系），
/// 只上传这些帧；后台挑出等角度的 72 张、防抖后发布。重新上传会替换掉现在的。
/// </summary>
[ApiController]
[Route("api/owner/cars/{carId}/spin")]
public class SpinController(RentalinkDbContext db, OwnedCars owned, AppFileStore files, SpinQueue queue) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<SpinStateDto>> Get(string carId, CancellationToken cancellationToken)
    {
        var car = await owned.FindAsync(carId, cancellationToken);
        return car is null ? NotFound() : CarPresenter.SpinState(car);
    }

    /// <summary>上传按时间顺序抽好的帧（frames，JPEG，按上传顺序就是时间顺序）。</summary>
    [HttpPost]
    [RequestSizeLimit(SpinRules.MaxFrames * SpinRules.MaxFrameBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = SpinRules.MaxFrames * SpinRules.MaxFrameBytes, ValueCountLimit = SpinRules.MaxFrames + 10)]
    public async Task<ActionResult<SpinStateDto>> Upload(string carId, [FromForm] List<IFormFile> frames, CancellationToken cancellationToken)
    {
        var car = await owned.FindAsync(carId, cancellationToken);
        if (car is null)
        {
            return NotFound();
        }

        if (car.SpinBuilding)
        {
            return this.Conflict(Text.L("上一段视频还在处理，请等它完成。", "The previous video is still being processed. Please wait for it to finish."));
        }

        if (frames.Count < SpinRules.MinFrames || frames.Count > SpinRules.MaxFrames)
        {
            return this.Invalid(Text.L(
                $"需要 {SpinRules.MinFrames}–{SpinRules.MaxFrames} 张画面，收到 {frames.Count} 张。视频可能太短，请重拍。",
                $"Need {SpinRules.MinFrames}–{SpinRules.MaxFrames} frames but got {frames.Count}. The video may be too short; please shoot again."));
        }

        if (frames.Any(f => f.Length is < 1 or > SpinRules.MaxFrameBytes || !string.Equals(f.ContentType, "image/jpeg", StringComparison.OrdinalIgnoreCase)))
        {
            return this.Invalid(Text.L("画面格式不对（要 JPEG，每张不超过 3 MB）。", "Frames must be JPEG images of at most 3 MB each."));
        }

        files.DeleteFolder(SpinProcessing.SourceFolder(carId));
        for (var i = 0; i < frames.Count; i++)
        {
            await using var stream = frames[i].OpenReadStream();
            await files.SaveAsync($"{SpinProcessing.SourceFolder(carId)}/{i:000}.jpg", stream, cancellationToken);
        }

        car.SpinBuilding = true;
        car.SpinError = null;
        await db.SaveChangesAsync(cancellationToken);
        queue.Enqueue(carId);
        return CarPresenter.SpinState(car);
    }

    /// <summary>删掉车外 360（租户页面不再显示）。</summary>
    [HttpDelete]
    public async Task<ActionResult<SpinStateDto>> Delete(string carId, CancellationToken cancellationToken)
    {
        var car = await owned.FindAsync(carId, cancellationToken);
        if (car is null)
        {
            return NotFound();
        }

        if (car.SpinBuilding)
        {
            return this.Conflict(Text.L("正在处理，请等它完成再删。", "It's still processing. Please wait for it to finish."));
        }

        files.DeleteFolder(SpinProcessing.Folder(carId));
        car.SpinVersion = 0;
        car.SpinFrames = 0;
        car.SpinWarnings = [];
        car.SpinError = null;
        await db.SaveChangesAsync(cancellationToken);
        return CarPresenter.SpinState(car);
    }
}
