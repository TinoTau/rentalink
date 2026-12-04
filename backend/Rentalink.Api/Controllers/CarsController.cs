using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rentalink.Api.Data;
using Rentalink.Api.DTOs;
using Rentalink.Api.Services;

namespace Rentalink.Api.Controllers;

/// <summary>租户看到的车辆：只列出已上架、资料都有效的车。不需要登录。</summary>
[ApiController]
[AllowAnonymous]
[Route("api/cars")]
public class CarsController(RentalinkDbContext db, CarPresenter presenter, AppFileStore files) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<CarDto>>> List(CancellationToken cancellationToken)
    {
        var cars = await db.Cars.Include(c => c.Owner).OrderBy(c => c.DailyRate).ToListAsync(cancellationToken);
        var visible = cars.Where(c => Compliance.Visible(c, c.Owner)).ToList();
        var ids = visible.Select(c => c.Id).ToList();
        var photos = await db.CarPhotos.Where(p => ids.Contains(p.CarId) && p.Stage == "listing").ToListAsync(cancellationToken);
        return visible.Select(c => CarPresenter.Car(c, CarPresenter.Latest(photos.Where(p => p.CarId == c.Id)))).ToList();
    }

    [HttpGet("{carId}")]
    public async Task<ActionResult<CarDto>> Get(string carId, CancellationToken cancellationToken)
    {
        var car = await db.Cars.Include(c => c.Owner).FirstOrDefaultAsync(c => c.Id == carId, cancellationToken);
        if (car is null || !Compliance.Visible(car, car.Owner))
        {
            return NotFound();
        }

        return CarPresenter.Car(car, await presenter.ListingPhotosAsync(carId, cancellationToken));
    }

    /// <summary>登记照片（外观）。只给当前展示的照片；旧照片和交接照片不从这里读。</summary>
    [HttpGet("{carId}/photos/{photoId:guid}/file")]
    public async Task<IActionResult> Photo(string carId, Guid photoId, CancellationToken cancellationToken)
    {
        var photo = await db.CarPhotos.FirstOrDefaultAsync(p => p.Id == photoId && p.CarId == carId && p.Stage == "listing", cancellationToken);
        return this.StoredFile(files, photo?.FilePath, "public, max-age=31536000, immutable");
    }

    [HttpGet("{carId}/policy")]
    public async Task<IActionResult> Policy(string carId, CancellationToken cancellationToken)
    {
        var path = await db.Cars.Where(c => c.Id == carId).Select(c => c.PolicyPath).FirstOrDefaultAsync(cancellationToken);
        return this.StoredFile(files, path, "public, no-cache");
    }

    /// <summary>漫游机位的全景图。地址带版本号，换图后地址就变。</summary>
    /// <summary>车外 360 的一张（size：full / small，index 从 0 开始）。地址带版本号，可以长期缓存。</summary>
    [HttpGet("{carId}/spin/{size}/{index:int}")]
    public async Task<IActionResult> Spin(string carId, string size, int index, CancellationToken cancellationToken)
    {
        var car = await db.Cars.AsNoTracking().FirstOrDefaultAsync(c => c.Id == carId, cancellationToken);
        if (car is null || car.SpinVersion == 0 || size is not ("full" or "small") || index < 0 || index >= car.SpinFrames)
        {
            return NotFound();
        }

        return this.StoredFile(files, Services.Spin.SpinProcessing.FramePath(carId, car.SpinVersion, size, index), "public, max-age=31536000, immutable");
    }

    [HttpGet("{carId}/tour/{nodeId}")]
    public async Task<IActionResult> TourImage(string carId, string nodeId, CancellationToken cancellationToken)
    {
        var car = await db.Cars.FirstOrDefaultAsync(c => c.Id == carId, cancellationToken);
        var node = car?.TourNodes.FirstOrDefault(n => n.Id == nodeId);
        return this.StoredFile(files, node?.File, "public, max-age=31536000, immutable");
    }

    /// <summary>机位的深度图（PNG，毫米：红 = 高 8 位，绿 = 低 8 位）。</summary>
    [HttpGet("{carId}/tour/{nodeId}/depth")]
    public async Task<IActionResult> TourDepth(string carId, string nodeId, CancellationToken cancellationToken)
    {
        var car = await db.Cars.FirstOrDefaultAsync(c => c.Id == carId, cancellationToken);
        var node = car?.TourNodes.FirstOrDefault(n => n.Id == nodeId);
        return this.StoredFile(files, node?.Depth, "public, max-age=31536000, immutable");
    }
}
