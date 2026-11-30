using Rentalink.Api.Data;
using Rentalink.Api.Models;
using Rentalink.Api.Services.Recognition;

namespace Rentalink.Api.Services;

/// <summary>
/// 收一张引导拍照的照片：转成 JPEG 存档，交给 AI 检查拍得对不对，记一条 car_photos。
/// 车主登记和取车、还车都走这里。没有配置 AI 时照样保存，结论为 unchecked。
/// </summary>
public sealed class PhotoIntake(RentalinkDbContext db, AppFileStore files, PhotoChecker checker)
{
    public async Task<(CarPhoto? Photo, string? Error)> SaveAsync(
        Car car,
        Handover? handover,
        string stage,
        string angleKey,
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        var angle = PhotoAngles.ForStage(stage).FirstOrDefault(a => a.Key == angleKey);
        if (angle is null)
        {
            return (null, Text.L("没有这个拍摄角度。", "Unknown photo angle."));
        }

        if (file is null || file.Length < 1)
        {
            return (null, Text.L("请选择照片。", "Please choose a photo."));
        }

        if (file.Length > AppFileStore.PhotoLimit)
        {
            return (null, Text.L("照片不能超过 15MB。", "Photos must be 15 MB or smaller."));
        }

        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, cancellationToken);
        var stored = PhotoImage.ToJpeg(buffer.ToArray(), PhotoImage.StoreEdge);
        if (stored is null)
        {
            return (null, PhotoImage.Unreadable);
        }

        var photo = new CarPhoto
        {
            Id = Guid.NewGuid(),
            CarId = car.Id,
            HandoverId = handover?.Id,
            Stage = stage,
            Angle = angle.Key,
            Verdict = "unchecked",
            CreatedAt = DateTimeOffset.UtcNow
        };
        var folder = handover is null ? $"files/cars/{car.Id}/photos" : $"files/cars/{car.Id}/handovers/{handover.Id:N}";
        photo.FilePath = await files.SaveAsync($"{folder}/{photo.Id:N}.jpg", stored, cancellationToken);

        if (checker.Enabled)
        {
            try
            {
                var check = await checker.CheckAsync(angle, PhotoImage.ToJpeg(stored, PhotoImage.ModelEdge)!, cancellationToken);
                photo.Verdict = check.Pass ? "pass" : "retake";
                photo.Reason = check.Reason;
                photo.Readings = check.Readings;
                if (stage == "listing" && check.Pass && check.ColorName is string color && car.ColorName.Length == 0)
                {
                    car.ColorName = color;
                    car.ColorNameEn = check.ColorNameEn ?? "";
                    if (check.ColorHex is string hex && car.Color == Car.DefaultColor)
                    {
                        car.Color = hex;
                    }
                }
            }
            catch (VisionModelException exception)
            {
                // 检查没做成不影响保存，照片照样留着；把原因告诉拍照的人。
                photo.Reason = Text.Both(() => Text.L($"AI 检查没有完成：{exception.Message}", $"The AI check didn't finish: {exception.Message}"));
            }
        }

        // 重拍替换同一角度的旧照片。
        var previous = db.CarPhotos
            .Where(p => p.CarId == car.Id && p.HandoverId == photo.HandoverId && p.Stage == stage && p.Angle == angle.Key)
            .ToList();
        db.CarPhotos.RemoveRange(previous);
        db.CarPhotos.Add(photo);
        await db.SaveChangesAsync(cancellationToken);
        previous.ForEach(p => files.Delete(p.FilePath));
        return (photo, null);
    }
}
