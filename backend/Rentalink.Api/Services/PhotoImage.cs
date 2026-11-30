using SkiaSharp;

namespace Rentalink.Api.Services;

/// <summary>
/// 上传的照片统一转成 JPEG：按 EXIF 方向转正，长边缩到 <see cref="StoreEdge"/>（存档）或
/// <see cref="ModelEdge"/>（交给 AI，约 1,500 个视觉 token）。
/// </summary>
public static class PhotoImage
{
    public const int StoreEdge = 2400;
    public const int ModelEdge = 1280;
    public static string Unreadable => Text.L(
        "照片打不开，请上传 jpg / png / webp（iPhone 请在「设置 → 相机 → 格式」选「兼容性最佳」）。",
        "The photo can't be opened. Please upload jpg / png / webp (on iPhone: Settings → Camera → Formats → Most Compatible).");

    /// <summary>读不出来时返回 null。</summary>
    public static byte[]? ToJpeg(byte[] source, int maxEdge, int quality = 85)
    {
        using var codec = SKCodec.Create(new MemoryStream(source));
        if (codec is null)
        {
            return null;
        }

        using var decoded = SKBitmap.Decode(codec);
        if (decoded is null)
        {
            return null;
        }

        using var upright = Orient(decoded, codec.EncodedOrigin);
        using var fitted = Fit(upright, maxEdge);
        using var image = SKImage.FromBitmap(fitted);
        return image.Encode(SKEncodedImageFormat.Jpeg, quality)?.ToArray();
    }

    private static SKBitmap Fit(SKBitmap source, int maxEdge)
    {
        var longest = Math.Max(source.Width, source.Height);
        if (longest <= maxEdge)
        {
            return source.Copy();
        }

        var scale = maxEdge / (float)longest;
        var info = new SKImageInfo(Math.Max(1, (int)(source.Width * scale)), Math.Max(1, (int)(source.Height * scale)));
        return source.Resize(info, SKFilterQuality.High) ?? source.Copy();
    }

    private static SKBitmap Orient(SKBitmap source, SKEncodedOrigin origin)
    {
        var (degrees, swap) = origin switch
        {
            SKEncodedOrigin.BottomRight => (180, false),
            SKEncodedOrigin.RightTop => (90, true),
            SKEncodedOrigin.LeftBottom => (270, true),
            _ => (0, false)
        };
        if (degrees == 0)
        {
            return source.Copy();
        }

        var rotated = new SKBitmap(swap ? source.Height : source.Width, swap ? source.Width : source.Height);
        using var canvas = new SKCanvas(rotated);
        canvas.Translate(rotated.Width / 2f, rotated.Height / 2f);
        canvas.RotateDegrees(degrees);
        canvas.Translate(-source.Width / 2f, -source.Height / 2f);
        canvas.DrawBitmap(source, 0, 0);
        return rotated;
    }
}
