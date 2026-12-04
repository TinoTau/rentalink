using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using Rentalink.Api.Data;
using Rentalink.Api.Models;
using Rentalink.Api.Services.Tour;

namespace Rentalink.Api.Services.Spin;

/// <summary>车外 360 的处理队列：一辆车一个任务，同一辆车排着的不重复排。</summary>
public sealed class SpinQueue
{
    private readonly Channel<string> _channel = Channel.CreateUnbounded<string>();

    public void Enqueue(string carId) => _channel.Writer.TryWrite(carId);

    public IAsyncEnumerable<string> ReadAllAsync(CancellationToken cancellationToken) => _channel.Reader.ReadAllAsync(cancellationToken);
}

/// <summary>后台逐个处理；启动时把上次没做完的重新排队。</summary>
public sealed class SpinWorker(SpinQueue queue, IServiceScopeFactory scopes, ILogger<SpinWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RentalinkDbContext>();
            var pending = await db.Cars.Where(c => c.SpinBuilding).Select(c => c.Id).ToListAsync(stoppingToken);
            pending.ForEach(queue.Enqueue);
        }

        await foreach (var carId in queue.ReadAllAsync(stoppingToken))
        {
            using var scope = scopes.CreateScope();
            try
            {
                await scope.ServiceProvider.GetRequiredService<SpinProcessing>().BuildAsync(carId, stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Exterior 360 for car {Car} failed", carId);
            }
        }
    }
}

/// <summary>
/// 车外 360：车主绕车一圈拍的视频，浏览器里先按时间均匀抽好帧上传（视频本身不上传）。
/// 这里交给 Python（tools/pano/pano/spin.py）挑出等角度的一组画面、防抖，发布成新版本，删掉上传的帧和旧版本。
/// </summary>
public sealed class SpinProcessing(RentalinkDbContext db, AppFileStore files, PanoTool pano, ILogger<SpinProcessing> logger)
{
    public static string Folder(string carId) => $"files/cars/{carId}/spin";

    public static string SourceFolder(string carId) => $"{Folder(carId)}/source";

    public static string VersionFolder(string carId, int version) => $"{Folder(carId)}/v{version}";

    /// <summary>发布出去的一张：size 是 full（长边 1280）或 small（长边 640）。</summary>
    public static string FramePath(string carId, int version, string size, int index) => $"{VersionFolder(carId, version)}/{size}/{index:00}.jpg";

    public async Task BuildAsync(string carId, CancellationToken cancellationToken)
    {
        var car = await db.Cars.FindAsync([carId], cancellationToken);
        if (car is null || !car.SpinBuilding)
        {
            return;
        }

        var version = car.SpinVersion + 1;
        var output = files.Resolve(VersionFolder(carId, version))!;
        try
        {
            if (Directory.Exists(output))
            {
                Directory.Delete(output, true);
            }

            var result = await pano.SpinAsync(files.Resolve(SourceFolder(carId))!, output, cancellationToken);
            var previous = car.SpinVersion;
            car.SpinVersion = version;
            car.SpinFrames = result.Frames;
            car.SpinWidth = result.Width;
            car.SpinHeight = result.Height;
            car.SpinDragLeftNext = result.DragLeftNext;
            car.SpinWarnings = result.Warnings;
            car.SpinError = null;
            car.SpinBuilding = false;
            await db.SaveChangesAsync(cancellationToken);
            files.DeleteFolder(SourceFolder(carId));
            if (previous > 0)
            {
                files.DeleteFolder(VersionFolder(carId, previous));
            }

            logger.LogInformation("Exterior 360 for car {Car}: version {Version}, {Frames} frames, warnings {Warnings}", carId, version, result.Frames, string.Join(",", result.Warnings));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            car.SpinBuilding = false;
            car.SpinError = exception is LocalizedException local
                ? local.Local
                : new LocalText($"处理出错：{exception.Message}", $"Processing failed: {exception.Message}");
            await db.SaveChangesAsync(CancellationToken.None);
            files.DeleteFolder(SourceFolder(carId));
            if (Directory.Exists(output))
            {
                Directory.Delete(output, true);
            }

            throw;
        }
    }
}

/// <summary>Python 返回的结果。Warnings 见 <see cref="SpinRules"/>。</summary>
public sealed record SpinResult(int Frames, int Width, int Height, bool DragLeftNext, List<string> Warnings);

/// <summary>车外 360 的拍摄要求和提示文字。</summary>
public static class SpinRules
{
    /// <summary>浏览器从视频里抽多少帧上传（时间上均匀），Python 再从中挑出等角度的 72 张。</summary>
    public const int MinFrames = 24;
    public const int MaxFrames = 400;
    public const long MaxFrameBytes = 3_000_000;

    public static List<string> Guide() =>
    [
        Text.L("手机横拿，不要用 0.5× 广角，不要变焦。", "Hold the phone sideways (landscape). Don't use the 0.5× ultra-wide or zoom."),
        Text.L("站在离车 2–3 米、和车门把手差不多高的位置，从车头左前角开始。", "Stand 2–3 m from the car at about door-handle height, starting at the front-left corner."),
        Text.L("一边走一边让车保持在画面正中间，匀速绕车走一整圈，回到起点再停。", "Keep the car in the middle of the frame and walk one full circle at a steady pace, stopping where you started."),
        Text.L("选光线均匀的时候拍，周围不要有人和别的车挡住。", "Shoot in even light, with no people or other cars in the way."),
    ];

    public static string Warning(string code) => code switch
    {
        "no_loop" => Text.L("没有找到回到起点的画面，可能没走满一圈或走过了头，转到最后可能会跳一下。建议重拍，回到起点再停。", "Couldn't find where the circle closes, so it may jump at the end. Try again and stop where you started."),
        "few_frames" => Text.L("视频太短，画面不够 72 张，转起来会一跳一跳。建议走慢一点重拍（40 秒以上）。", "The video is too short for 72 views, so the spin will look jumpy. Walk more slowly (40 s or more)."),
        "blurry" => Text.L("有些画面太模糊或太暗，转到那里可能不顺。", "Some frames were too blurry or dark, so the spin may not be smooth there."),
        "unstable" => Text.L("有些地方没法防抖，车在画面里可能会跳。", "Some parts couldn't be steadied, so the car may jump in the frame."),
        "shaky" => Text.L("手抖或离车远近变化比较大，四周裁掉得比较多。拍的时候尽量和车保持同样距离。", "The camera moved around a lot, so the edges were cropped more. Try to keep the same distance from the car."),
        _ => code,
    };
}
