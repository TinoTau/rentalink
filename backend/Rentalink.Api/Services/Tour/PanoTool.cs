using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Rentalink.Api.Services.Tour;

/// <summary>配置节 <c>Pano</c>：调用 tools/pano/cli.py 的 Python 解释器和脚本路径（相对后端目录）。</summary>
public sealed class PanoOptions
{
    public string Python { get; set; } = "python";
    public string Script { get; set; } = "../../tools/pano/cli.py";
}

public sealed record PanoCandidate(double Time, string Image, string Review, double GravityError, double Exposure);

/// <summary>
/// analyze 的结果。Problems 是拍摄本身的问题（文件不对、没停稳、镜头朝向），用 <see cref="TourRules.Messages"/> 的代码。
/// PoleYaw：杆子（也就是拍摄者）在全景图里的方位角，由陀螺仪 / 重力算出（相机装在杆子上，杆子沿相机的「下」方向）。
/// </summary>
public sealed record PanoAnalysis(DateTimeOffset? CapturedAt, List<string> Problems, List<PanoCandidate> Candidates, double? PoleYaw = null);

/// <summary>ZoneVotes：几帧里 AI 各判成哪一排；ZoneFixed：车主手动改过，build 核对排时不动它。</summary>
public sealed record PanoBuildItem(string Id, string Image, double WindscreenYaw, double[]? Person, string? Zone, Dictionary<string, int>? ZoneVotes = null, bool ZoneFixed = false);

/// <summary>build 的一个机位：转正后的全景、深度图（文件名，在 outDir 里）、位置（x 右、y 下、z 前）、去拍摄者的方式（erased / none / null）、拍摄者所在方位角。</summary>
/// <summary>Method：erased（车窗外的拍摄者用周围的画面补掉了；旧数据可能是 pair / partial）、none（人太大，没有补）、null（画面里没有人）。
/// PersonYaw：拍摄者在转正后全景里的方位角（度），车主检查时直接转到那个方向。</summary>
public sealed record PanoBuildNode(string Id, string File, string Depth, double[] Position, string? Method, string? Zone, double? PersonYaw = null);

/// <summary>Warnings 是代码:拍摄 id（person_left、erased、unplaced；旧数据还有 patched），展示时见 TourRules.Warning。</summary>
public sealed record PanoBuildResult(List<PanoBuildNode> Nodes, List<string> Warnings);

public sealed class PanoToolException(string zh, string en) : LocalizedException(zh, en);

/// <summary>
/// 全景视频的图像处理交给 Python 命令行（拼接、读 IMU、转水平、修图），后端像调用 ffmpeg 一样调用它。
/// 只有两个命令：analyze（一段视频 → 候选帧）和 build（一辆车所有选好的帧 → 去掉拍摄者、按车身转正、
/// 算出各机位的位置和深度，可以在车里走动的漫游）。
/// </summary>
public sealed class PanoTool(IOptions<PanoOptions> options, IWebHostEnvironment env)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private string Script => Path.GetFullPath(Path.Combine(env.ContentRootPath, options.Value.Script));

    public async Task<PanoAnalysis> AnalyzeAsync(string source, string workDir, CancellationToken cancellationToken)
    {
        await RunAsync(["analyze", source, workDir], null, cancellationToken);
        var text = await File.ReadAllTextAsync(Path.Combine(workDir, "analysis.json"), cancellationToken);
        return JsonSerializer.Deserialize<PanoAnalysis>(text, Json)!;
    }

    public async Task<PanoBuildResult> BuildAsync(IReadOnlyList<PanoBuildItem> items, string outDir, string suffix, CancellationToken cancellationToken)
    {
        var input = JsonSerializer.Serialize(new { items, outDir, suffix }, Json);
        var output = await RunAsync(["build"], input, cancellationToken);
        return JsonSerializer.Deserialize<PanoBuildResult>(output, Json)!;
    }

    /// <summary>车外 360：source 里按时间排好的帧 → outDir 里等角度的 full/small 两套画面。</summary>
    public async Task<Rentalink.Api.Services.Spin.SpinResult> SpinAsync(string source, string outDir, CancellationToken cancellationToken)
    {
        var output = await RunAsync(["spin", source, outDir], null, cancellationToken);
        return JsonSerializer.Deserialize<Rentalink.Api.Services.Spin.SpinResult>(output, Json)!;
    }

    private async Task<string> RunAsync(IReadOnlyList<string> arguments, string? stdin, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(options.Value.Python)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8
        };
        start.Environment["PYTHONIOENCODING"] = "utf-8";
        start.ArgumentList.Add("-I");
        start.ArgumentList.Add(Script);
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = start };
        try
        {
            process.Start();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            throw new PanoToolException(
                $"找不到 Python（{options.Value.Python}）。请安装 Python 3，并运行 pip install -r tools/pano/requirements.txt。",
                $"Python not found ({options.Value.Python}). Install Python 3 and run pip install -r tools/pano/requirements.txt.");
        }

        await process.StandardInput.WriteAsync(stdin ?? "");
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        if (process.ExitCode != 0)
        {
            var message = (await error).Trim();
            var last = message.Split('\n').LastOrDefault()?.Trim();
            var detail = string.IsNullOrEmpty(last) ? $"exit code {process.ExitCode}" : last;
            throw new PanoToolException($"全景处理出错：{detail}", $"Panorama processing failed: {detail}");
        }

        return await output;
    }
}
