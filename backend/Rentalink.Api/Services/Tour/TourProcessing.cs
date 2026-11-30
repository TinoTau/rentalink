using System.Collections.Concurrent;
using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using Rentalink.Api.Data;
using Rentalink.Api.Models;
using Rentalink.Api.Services.Recognition;

namespace Rentalink.Api.Services.Tour;

/// <summary>后台任务：处理一段拍摄，或重新生成一辆车的漫游。</summary>
public sealed record TourJob(Guid? CaptureId, string? CarId);

/// <summary>待处理的任务。一次只做一件（拼接、深度估计都很吃内存和 CPU）。同一辆车的「重新生成」在队列里只留一个。</summary>
public sealed class TourQueue
{
    private readonly Channel<TourJob> _channel = Channel.CreateUnbounded<TourJob>();
    private readonly ConcurrentDictionary<string, byte> _builds = new();

    public void Enqueue(Guid captureId) => _channel.Writer.TryWrite(new TourJob(captureId, null));

    public void EnqueueBuild(string carId)
    {
        if (_builds.TryAdd(carId, 0))
        {
            _channel.Writer.TryWrite(new TourJob(null, carId));
        }
    }

    public void Started(TourJob job)
    {
        if (job.CarId is not null)
        {
            _builds.TryRemove(job.CarId, out _);
        }
    }

    public IAsyncEnumerable<TourJob> ReadAllAsync(CancellationToken cancellationToken) => _channel.Reader.ReadAllAsync(cancellationToken);
}

/// <summary>后台逐个处理队列；启动时把上次没做完的重新排队。</summary>
public sealed class TourWorker(TourQueue queue, IServiceScopeFactory scopes, ILogger<TourWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RentalinkDbContext>();
            var pending = await db.TourCaptures
                .Where(c => c.Status == "queued" || c.Status == "processing")
                .OrderBy(c => c.CreatedAt)
                .Select(c => c.Id)
                .ToListAsync(stoppingToken);
            pending.ForEach(queue.Enqueue);
            var building = await db.Cars.Where(c => c.TourBuilding).Select(c => c.Id).ToListAsync(stoppingToken);
            building.ForEach(queue.EnqueueBuild);
        }

        await foreach (var job in queue.ReadAllAsync(stoppingToken))
        {
            queue.Started(job);
            using var scope = scopes.CreateScope();
            var processing = scope.ServiceProvider.GetRequiredService<TourProcessing>();
            try
            {
                if (job.CaptureId is Guid id)
                {
                    await processing.ProcessAsync(id, stoppingToken);
                }
                else
                {
                    await processing.BuildAsync(job.CarId!, stoppingToken);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Interior panorama job {Job} failed", job);
            }
        }
    }
}

/// <summary>
/// 一段拍摄的处理：Python 找停稳的片段并转水平 → AI 判读几帧（区域、车头方向、拍摄者范围）→ 选一帧或给出重拍原因。
/// 每段处理完，排队重新生成这辆车的漫游（所有段都处理完才真正生成）。
/// </summary>
public sealed class TourProcessing(RentalinkDbContext db, AppFileStore files, PanoTool pano, TourReviewer reviewer, TourQueue queue)
{
    public static string CaptureFolder(TourCapture capture) => $"files/cars/{capture.CarId}/tour/{capture.Id:N}";

    public static string SourcePath(TourCapture capture) => $"{CaptureFolder(capture)}/source.insv";

    public async Task ProcessAsync(Guid captureId, CancellationToken cancellationToken)
    {
        var capture = await db.TourCaptures.FindAsync([captureId], cancellationToken);
        if (capture is null || capture.Status is "done" or "failed")
        {
            return;
        }

        var workDir = files.Resolve(CaptureFolder(capture))!;
        try
        {
            await SetStageAsync(capture, "stitching", cancellationToken);
            var analysis = await pano.AnalyzeAsync(files.Resolve(SourcePath(capture))!, workDir, cancellationToken);
            capture.CapturedAt = analysis.CapturedAt;
            files.Delete(SourcePath(capture));

            if (analysis.Problems.Count > 0)
            {
                Finish(capture, null, null, analysis.Problems.Select(TourRules.Problem).ToList());
            }
            else
            {
                await SetStageAsync(capture, "reviewing", cancellationToken);
                var reviewed = new List<(PanoCandidate Candidate, TourReview Review)>();
                foreach (var candidate in analysis.Candidates)
                {
                    var jpeg = await File.ReadAllBytesAsync(Path.Combine(workDir, candidate.Review), cancellationToken);
                    reviewed.Add((candidate, (await reviewer.ReviewAsync(jpeg, cancellationToken)).WithPole(analysis.PoleYaw)));
                }

                var (choice, zone, problems) = Choose(reviewed, CaptureFolder(capture));
                Finish(capture, choice, zone, problems);
            }
        }
        catch (LocalizedException exception)
        {
            capture.Status = "failed";
            capture.Stage = null;
            capture.Error = exception.Local;
        }

        await db.SaveChangesAsync(cancellationToken);
        await RequestBuildAsync(capture.CarId, cancellationToken);
    }

    /// <summary>标记「正在生成」并排队。生成本身在后台任务里做（几分钟）。</summary>
    public async Task RequestBuildAsync(string carId, CancellationToken cancellationToken)
    {
        var car = await db.Cars.SingleAsync(c => c.Id == carId, cancellationToken);
        car.TourBuilding = true;
        car.TourError = null;
        await db.SaveChangesAsync(cancellationToken);
        queue.EnqueueBuild(carId);
    }

    private async Task SetStageAsync(TourCapture capture, string stage, CancellationToken cancellationToken)
    {
        capture.Status = "processing";
        capture.Stage = stage;
        await db.SaveChangesAsync(cancellationToken);
    }

    private static void Finish(TourCapture capture, TourChoice? choice, string? zone, List<TourProblem> problems)
    {
        capture.Status = "done";
        capture.Stage = null;
        capture.Chosen = choice;
        capture.Zone = zone;
        capture.Problems = problems;
        capture.Verdict = choice is null ? "retake" : "pass";
    }

    /// <summary>
    /// 能用的帧：在车里、看得到前挡风、不模糊、不太暗。拍摄者不算问题（生成漫游时会去掉）。
    /// 能用的里依次比较：拍摄者占的范围小 → 亮度 → 重力误差小。都不能用时，按问题最少的那一帧给出重拍原因。
    /// </summary>
    public static (TourChoice? Choice, string? Zone, List<TourProblem> Problems) Choose(
        IReadOnlyList<(PanoCandidate Candidate, TourReview Review)> reviewed,
        string folder)
    {
        static List<string> Failures(PanoCandidate c, TourReview r)
        {
            var codes = new List<string>();
            if (!r.InsideCar)
            {
                codes.Add("outside");
            }
            else if (r.WindscreenYaw is null)
            {
                codes.Add("no_windscreen");
            }

            if (r.Blurry)
            {
                codes.Add("blurry");
            }

            if (c.Exposure < TourRules.TooDark)
            {
                codes.Add("too_dark");
            }

            return codes;
        }

        static double PersonArea(double[]? box) => box is null ? 0 : (((box[1] - box[0]) % 360 + 360) % 360) * (box[3] - box[2]);

        var ranked = reviewed
            .Select(item => (item.Candidate, item.Review, Failures: Failures(item.Candidate, item.Review)))
            .OrderBy(item => item.Failures.Count)
            .ThenBy(item => PersonArea(item.Review.Person))
            .ThenByDescending(item => Math.Min(item.Candidate.Exposure, TourRules.LowLight))
            .ThenBy(item => item.Candidate.GravityError)
            .ToList();
        if (ranked.Count == 0)
        {
            return (null, null, [TourRules.Problem("no_steady")]);
        }

        var best = ranked[0];
        if (best.Failures.Count > 0)
        {
            return (null, null, best.Failures.Select(TourRules.Problem).ToList());
        }

        // 区域取几帧里最多的说法（同一段拍摄位置不变，个别帧判断错时以多数为准）
        var votes = reviewed.Select(r => r.Review.Zone).OfType<string>().GroupBy(z => z).ToDictionary(g => g.Key, g => g.Count());
        var zone = votes.OrderByDescending(v => v.Value).Select(v => v.Key).FirstOrDefault();
        return (new TourChoice($"{folder}/{best.Candidate.Image}", best.Review.WindscreenYaw!.Value, best.Review.Person, best.Candidate.Exposure, votes), zone, []);
    }

    /// <summary>
    /// 用所有通过检查的拍摄重新生成漫游：去掉拍摄者、按车身转正、算出位置和深度。
    /// 还有拍摄没处理完时先不生成（最后一段处理完会再排队）。一段都没有时漫游为空。
    /// </summary>
    public async Task BuildAsync(string carId, CancellationToken cancellationToken)
    {
        var car = await db.Cars.SingleOrDefaultAsync(c => c.Id == carId, cancellationToken);
        if (car is null)
        {
            return;
        }

        var captures = await db.TourCaptures.Where(c => c.CarId == carId).OrderBy(c => c.CreatedAt).ToListAsync(cancellationToken);
        if (captures.Any(c => c.Status is "queued" or "processing"))
        {
            return;
        }

        car.TourBuilding = true;
        await db.SaveChangesAsync(cancellationToken);
        var passing = captures.Where(c => c.Verdict == "pass" && c.Chosen is not null).ToList();
        var published = $"files/cars/{car.Id}/tour/published";
        var version = car.TourVersion + 1;
        var old = car.TourNodes.SelectMany(n => new[] { n.File, n.Depth }).OfType<string>().ToHashSet();
        try
        {
            var result = passing.Count == 0
                ? new PanoBuildResult([], [])
                : await pano.BuildAsync(
                    passing.Select(c => new PanoBuildItem(c.Id.ToString("N"), files.Resolve(c.Chosen!.Image)!, c.Chosen.WindscreenYaw, c.Chosen.Person, c.Zone, c.Chosen.ZoneVotes, c.ZoneByOwner)).ToList(),
                    files.Resolve(published)!,
                    $"v{version}",
                    cancellationToken);
            var exposure = passing.ToDictionary(c => c.Id.ToString("N"), c => c.Chosen!.Exposure);
            // build 按「左右成对、每个车窗一段」核对过排（zone_moved），写回列表，车主看到的就是漫游用的
            foreach (var node in result.Nodes)
            {
                var capture = passing.First(c => c.Id.ToString("N") == node.Id);
                if (!capture.ZoneByOwner && node.Zone is not null)
                {
                    capture.Zone = node.Zone;
                }
            }

            car.TourNodes = Order(result.Nodes)
                .Select(n => new TourNode(n.Node.Id, n.Label, $"{published}/{n.Node.File}", $"{published}/{n.Node.Depth}", n.Node.Position, exposure[n.Node.Id] < TourRules.LowLight, n.Node.PersonYaw))
                .ToList();
            car.TourVersion = version;
            car.TourWarnings = [.. result.Warnings, .. Warnings(passing)];
            car.TourError = null;
        }
        catch (LocalizedException exception)
        {
            car.TourError = exception.Local;
        }

        car.TourBuilding = false;
        await db.SaveChangesAsync(cancellationToken);
        foreach (var file in old.Except(car.TourNodes.SelectMany(n => new[] { n.File, n.Depth }).OfType<string>()))
        {
            files.Delete(file);
        }
    }

    /// <summary>从车头到车尾排；同一区域里按左右起名。第一个是详情页打开时站的位置（最靠前的那个）。</summary>
    public static List<(PanoBuildNode Node, string Label)> Order(IReadOnlyList<PanoBuildNode> nodes)
    {
        var labelled = new List<(PanoBuildNode Node, string Label)>();
        foreach (var group in nodes.GroupBy(n => n.Zone ?? "inside"))
        {
            var row = group.OrderBy(n => n.Position[0]).ToList();
            for (var i = 0; i < row.Count; i++)
            {
                var side = row.Count == 1 ? "" : i == 0 ? ":left" : i == row.Count - 1 ? ":right" : ":middle";
                labelled.Add((row[i], group.Key + side));
            }
        }

        return labelled.OrderByDescending(n => n.Node.Position[2]).ToList();
    }

    /// <summary>拍摄时间相差太久的提醒，存成 session_gap:&lt;最后拍的那段&gt;。</summary>
    public static List<string> Warnings(IReadOnlyList<TourCapture> captures)
    {
        var times = captures.Where(c => c.CapturedAt is not null).Select(c => (c.Id, Time: c.CapturedAt!.Value)).ToList();
        if (times.Count < 2 || times.Max(t => t.Time) - times.Min(t => t.Time) <= TourRules.SessionLimit)
        {
            return [];
        }

        return [$"session_gap:{times.MaxBy(t => t.Time).Id:N}"];
    }
}
