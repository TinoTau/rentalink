using Rentalink.Api.Data;
using Rentalink.Api.Models;
using Rentalink.Api.Services.Recognition;

namespace Rentalink.Api.Services;

/// <summary>
/// 登记资料：拍照（或 PDF）→ 存档 → AI 读字段 → 车主核对确认 → 写入车辆 / 车主资料。
/// 没有配置 AI 时直接进入手动填写（status = manual）。
/// </summary>
public sealed class DocumentIntake(RentalinkDbContext db, AppFileStore files, DocumentReader reader)
{
    public async Task<(CarDocument? Document, string? Error)> SaveAsync(
        User owner,
        Car? car,
        DocumentKind kind,
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length < 1)
        {
            return (null, Text.L("请选择照片或文件。", "Please choose a photo or file."));
        }

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var isPdf = extension == ".pdf";
        if ((isPdf && !kind.AcceptsPdf) || !AppFileStore.DocumentExtensions.Contains(extension))
        {
            return (null, kind.AcceptsPdf
                ? Text.L("请上传 jpg / png / webp 照片或 PDF。", "Please upload a jpg / png / webp photo or a PDF.")
                : Text.L("请上传 jpg / png / webp 照片。", "Please upload a jpg / png / webp photo."));
        }

        if (file.Length > AppFileStore.DocumentLimit)
        {
            return (null, Text.L("文件不能超过 15MB。", "Files must be 15 MB or smaller."));
        }

        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, cancellationToken);
        var bytes = isPdf ? buffer.ToArray() : PhotoImage.ToJpeg(buffer.ToArray(), PhotoImage.StoreEdge);
        if (bytes is null)
        {
            return (null, PhotoImage.Unreadable);
        }

        var document = new CarDocument
        {
            Id = Guid.NewGuid(),
            OwnerId = owner.Id,
            CarId = car?.Id,
            Kind = kind.Key,
            Status = "manual",
            Fields = kind.Fields.ToDictionary(f => f.Key, _ => (string?)null),
            CreatedAt = DateTimeOffset.UtcNow
        };
        var folder = car is null ? $"files/owners/{owner.Id:N}/docs" : $"files/cars/{car.Id}/docs";
        document.FilePath = await files.SaveAsync($"{folder}/{document.Id:N}{(isPdf ? ".pdf" : ".jpg")}", bytes, cancellationToken);

        if (reader.Enabled)
        {
            try
            {
                var reading = await reader.ReadAsync(kind, isPdf ? "document.pdf" : "photo.jpg", bytes, cancellationToken);
                document.Fields = reading.Fields;
                document.Error = reading.Problem;
                document.Status = "recognized";
            }
            catch (VisionModelException exception)
            {
                document.Error = Text.Both(() => Text.L($"AI 没有读出来：{exception.Message} 请手动填写。", $"The AI couldn't read it: {exception.Message} Please fill it in by hand."));
            }
        }

        db.CarDocuments.Add(document);
        await db.SaveChangesAsync(cancellationToken);
        return (document, null);
    }

    /// <summary>车主核对后的字段写入车辆或车主资料。保单还会把原件记为详情页展示的保单。</summary>
    public async Task<string?> ConfirmAsync(CarDocument document, Car? car, User owner, Dictionary<string, string?> fields, CancellationToken cancellationToken)
    {
        var kind = DocumentKinds.Find(document.Kind)!;
        var known = kind.Fields.Select(f => f.Key).ToHashSet();
        var clean = fields.Where(f => known.Contains(f.Key)).ToDictionary(f => f.Key, f => f.Value);
        if (DocumentKinds.Apply(kind, clean, car, owner) is string error)
        {
            return error;
        }

        if (kind.Key == "policy")
        {
            car!.PolicyPath = document.FilePath;
        }

        document.Fields = clean;
        document.Status = "confirmed";
        document.ConfirmedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return null;
    }
}
