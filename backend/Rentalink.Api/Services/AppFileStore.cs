namespace Rentalink.Api.Services;

/// <summary>
/// 上传文件存在 App_Data/files/ 下，数据库只记相对路径（例如 files/cars/vellfire/photos/…jpg）。
/// 目录：cars/&lt;车&gt;/photos、docs、tour/&lt;拍摄&gt;、tour/published；owners/&lt;车主&gt;/docs。
/// 配置 Files:Root 可以换位置（自动化测试用临时目录，不碰网站自己的文件）。
/// </summary>
public sealed class AppFileStore(IWebHostEnvironment env, IConfiguration configuration)
{
    public const long PhotoLimit = 15_000_000;
    public const long DocumentLimit = 15_000_000;
    public const long VideoLimit = 8L * 1024 * 1024 * 1024;

    public static readonly HashSet<string> PhotoExtensions = [".jpg", ".jpeg", ".png", ".webp"];
    public static readonly HashSet<string> DocumentExtensions = [".jpg", ".jpeg", ".png", ".webp", ".pdf"];

    public string Root { get; } = configuration["Files:Root"] is { Length: > 0 } root ? root : Path.Combine(env.ContentRootPath, "App_Data");

    public async Task<string> SaveAsync(string relativePath, Stream content, CancellationToken cancellationToken)
    {
        var full = Resolve(relativePath) ?? throw new InvalidOperationException($"Path not allowed: {relativePath}");
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var part = full + ".part";
        await using (var file = File.Create(part))
        {
            await content.CopyToAsync(file, cancellationToken);
        }

        File.Move(part, full, overwrite: true);
        return relativePath;
    }

    public Task<string> SaveAsync(string relativePath, byte[] bytes, CancellationToken cancellationToken) =>
        SaveAsync(relativePath, new MemoryStream(bytes), cancellationToken);

    /// <summary>相对路径 → 绝对路径；跑出 App_Data 的路径返回 null。</summary>
    public string? Resolve(string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            return null;
        }

        var full = Path.GetFullPath(Path.Combine(Root, relativePath));
        return full.StartsWith(Path.GetFullPath(Root) + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? full : null;
    }

    public void Delete(string? relativePath)
    {
        if (Resolve(relativePath) is string full && File.Exists(full))
        {
            File.Delete(full);
        }
    }

    public void DeleteFolder(string relativePath)
    {
        if (Resolve(relativePath) is string full && Directory.Exists(full))
        {
            Directory.Delete(full, recursive: true);
        }
    }

    public static string ContentType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".webp" => "image/webp",
        ".pdf" => "application/pdf",
        _ => "application/octet-stream"
    };
}
