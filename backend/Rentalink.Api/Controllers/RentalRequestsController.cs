using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Rentalink.Api.Data;
using Rentalink.Api.DTOs;
using Rentalink.Api.Models;
using Rentalink.Api.Services;
using Rentalink.Api.Services.Recognition;

namespace Rentalink.Api.Controllers;

/// <summary>
/// 租车申请。租户不登录：
/// 1. 拍驾照正反面上传（建一份 draft，AI 读出内容回填表单，返回 Id + Secret）；
/// 2. 填好意向后带 Secret 提交（new），服务器再按同一套规则检查一遍，并对照照片的识别结果。
/// 车主在后台看自己车的申请、驾照照片和检查结果，以及这个人在租户库里的记录，接受或婉拒。
/// </summary>
[ApiController]
public class RentalRequestsController(
    RentalinkDbContext db, AuthSession session, AppFileStore files, LicenceReader reader, RenterMatcher matcher, ILogger<RentalRequestsController> log) : ControllerBase
{
    /// <summary>没提交的草稿（只拍了驾照）保留这么久，过期连照片一起删。</summary>
    public static readonly TimeSpan DraftLife = TimeSpan.FromDays(2);

    public const int MaxLicenceFiles = 4;

    /// <summary>
    /// 驾照文件：1–4 个（字段名随意，常用 files），照片（JPG / PNG / WebP）或 PDF，每个 15 MB 以内。
    /// 正反面可以分两张，也可以在一张里；非英文驾照可以把 NZTA 认可的翻译（PDF 或照片）一起传。
    /// </summary>
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.Licence)]
    [HttpPost("api/cars/{carId}/requests/licence")]
    [RequestSizeLimit(MaxLicenceFiles * AppFileStore.PhotoLimit + 100_000)]
    public async Task<ActionResult<LicenceUploadDto>> UploadLicence(string carId, CancellationToken cancellationToken)
    {
        var car = await db.Cars.Include(c => c.Owner).FirstOrDefaultAsync(c => c.Id == carId, cancellationToken);
        if (car is null || !Compliance.Visible(car, car.Owner))
        {
            return NotFound();
        }

        var form = await Request.ReadFormAsync(cancellationToken);
        if (form.Files.Count is < 1 or > MaxLicenceFiles)
        {
            return this.Invalid(Text.L($"请上传驾照（1 到 {MaxLicenceFiles} 个文件：照片或 PDF）。", $"Please upload your licence (1 to {MaxLicenceFiles} files: photos or PDF)."));
        }

        var stored = new List<(string Name, byte[] Bytes, bool Pdf)>();
        foreach (var file in form.Files)
        {
            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (file.Length > AppFileStore.DocumentLimit || !AppFileStore.DocumentExtensions.Contains(ext))
            {
                return this.Invalid(Text.L("驾照文件要是照片（JPG、PNG、WebP）或 PDF，每个 15 MB 以内。", "Licence files must be photos (JPG, PNG, WebP) or PDF, up to 15 MB each."));
            }

            using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer, cancellationToken);
            var bytes = buffer.ToArray();
            if (ext == ".pdf")
            {
                if (!bytes.AsSpan().StartsWith("%PDF"u8))
                {
                    return this.Invalid(Text.L("PDF 打不开，请重新导出或拍照上传。", "The PDF can't be opened; export it again or upload photos."));
                }

                stored.Add(($"licence-{stored.Count + 1}.pdf", bytes, true));
            }
            else
            {
                var jpeg = PhotoImage.ToJpeg(bytes, PhotoImage.StoreEdge);
                if (jpeg is null)
                {
                    return this.Invalid(PhotoImage.Unreadable);
                }

                stored.Add(($"licence-{stored.Count + 1}.jpg", jpeg, false));
            }
        }

        await DeleteStaleDraftsAsync(cancellationToken);

        var request = new RentalRequest
        {
            Id = Guid.NewGuid(), CarId = car.Id, Status = "draft", Secret = RequestRules.NewSecret(), Reference = await NewReferenceAsync(cancellationToken),
            CreatedAt = DateTimeOffset.UtcNow
        };
        foreach (var (name, bytes, _) in stored)
        {
            request.LicenceFiles.Add(await files.SaveAsync($"files/requests/{request.Id:N}/{name}", bytes, cancellationToken));
        }

        if (reader.Enabled)
        {
            try
            {
                var parts = stored.Select(f => f.Pdf ? (VisionPart)new VisionPart.Pdf(f.Bytes) : new VisionPart.Jpeg(PhotoImage.ToJpeg(f.Bytes, PhotoImage.ModelEdge)!)).ToList();
                request.Licence = await reader.ReadAsync(parts, cancellationToken);
                log.LogInformation("Licence read for request {Reference}: licence={IsLicence} country={Country} english={English} translation={Translation} problems={Problems}",
                    request.Reference, request.Licence.IsLicence, request.Licence.Country, request.Licence.English, request.Licence.TranslationIncluded,
                    string.Join(",", request.Licence.Problems));
            }
            catch (VisionModelException e)
            {
                request.LicenceError = e.Local;
            }
        }
        else
        {
            request.LicenceError = new LocalText("AI 识别没有开启，请照着驾照手动填写。", "AI reading is off; please fill in the details from your licence.");
        }

        db.RentalRequests.Add(request);
        await db.SaveChangesAsync(cancellationToken);
        return new LicenceUploadDto(
            request.Id, request.Secret, request.Licence,
            request.Licence?.Problems.Select(p => RequestRules.LicenceProblem(p).ToString()).ToList() ?? [],
            request.LicenceError?.ToString());
    }

    /// <summary>租户自己看提交过的申请（重新打开合同用）：带上 secret（请求头 X-Request-Secret）。不含驾照文件。</summary>
    [AllowAnonymous]
    [HttpGet("api/cars/{carId}/requests/{requestId:guid}")]
    public async Task<ActionResult<RenterRequestViewDto>> RenterView(string carId, Guid requestId, CancellationToken cancellationToken)
    {
        var request = await db.RentalRequests.FirstOrDefaultAsync(r => r.Id == requestId && r.CarId == carId && r.Status != "draft", cancellationToken);
        var secret = Request.Headers["X-Request-Secret"].ToString();
        if (request?.Intent is null || !SameSecret(request.Secret, secret))
        {
            return NotFound();
        }

        return new RenterRequestViewDto(request.Id, request.Reference, request.Status, RequestRules.StatusText(request.Status).ToString(), request.Intent,
            request.Licence?.TranslationIncluded == true ? request.Licence.TranslationRef ?? "" : null,
            request.Licence is { IsLicence: true, Expiry: null });
    }

    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.Submit)]
    [HttpPost("api/cars/{carId}/requests/{requestId:guid}/submit")]
    public async Task<ActionResult<RequestSubmittedDto>> Submit(string carId, Guid requestId, SubmitRequestDto body, CancellationToken cancellationToken)
    {
        var request = await db.RentalRequests.Include(r => r.Car).ThenInclude(c => c.Owner)
            .FirstOrDefaultAsync(r => r.Id == requestId && r.CarId == carId, cancellationToken);
        if (request is null || !SameSecret(request.Secret, body.Secret))
        {
            return NotFound();
        }

        if (request.Status != "draft")
        {
            return this.Conflict(Text.L($"这份申请已经提交过了（编号 {request.Reference}）。", $"This request was already sent (reference {request.Reference})."));
        }

        var intent = Trim(body.Intent);
        var missing = RequestRules.Missing(intent);
        if (missing.Count > 0)
        {
            return this.Invalid(Text.L($"还没填：{string.Join("、", missing)}", $"Still missing: {string.Join(", ", missing)}"));
        }

        if (!intent.SelfDriveOnly || !intent.Consent)
        {
            return this.Invalid(Text.L("请勾选只用于自驾，并同意把驾照和租车信息提供给车主。", "Please confirm self-drive only and agree to share your licence and rental details with the owner."));
        }

        var car = request.Car;
        var pickup = car.Pickups.FirstOrDefault(p => p.En == intent.Pickup);
        var ret = car.Returns.FirstOrDefault(p => p.En == intent.Return);
        if (pickup is null || ret is null)
        {
            return this.Invalid(Text.L("取车或还车地点不在这台车的选项里。", "The pick-up or return location isn't offered for this car."));
        }

        var checks = RequestRules.Check(car, intent, request.Licence);
        var blocking = checks.Where(c => c.Level == "bad" && !c.Code.StartsWith("photo_") && c.Code != "licence_expiry_photo" && c.Code != "years_photo").ToList();
        if (blocking.Count > 0)
        {
            return this.Invalid(string.Join(" ", blocking.Select(c => c.Text.ToString())));
        }

        request.Intent = intent;
        request.Checks = checks;
        request.Days = RequestRules.HireDays(intent);
        request.Total = request.Days * car.DailyRate + ret.Fee;
        request.Status = "new";
        request.SubmittedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        log.LogInformation("Rental request {Reference} for {Car}: {Days} days, checks {Checks}", request.Reference, car.Id, request.Days,
            string.Join(",", checks.Select(c => $"{c.Code}:{c.Level}")));
        return new RequestSubmittedDto(request.Id, request.Reference, checks.Select(Dto).ToList());
    }

    /// <summary>
    /// 租户取消申请（带 secret，请求头 X-Request-Secret）。还没提交的草稿连驾照文件一起删掉；
    /// 已提交的（新申请、已接受）改成 withdrawn，车主在申请列表里看得到。已经开始交车、或者车主已经处理完的不能再取消。
    /// </summary>
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.Cancel)]
    [HttpPost("api/cars/{carId}/requests/{requestId:guid}/cancel")]
    public async Task<ActionResult<RenterRequestViewDto>> Cancel(string carId, Guid requestId, CancellationToken cancellationToken)
    {
        var request = await db.RentalRequests.FirstOrDefaultAsync(r => r.Id == requestId && r.CarId == carId, cancellationToken);
        if (request is null || !SameSecret(request.Secret, Request.Headers["X-Request-Secret"].ToString()))
        {
            return NotFound();
        }

        if (request.Status == "draft")
        {
            files.DeleteFolder($"files/requests/{request.Id:N}");
            db.RentalRequests.Remove(request);
            await db.SaveChangesAsync(cancellationToken);
            return NoContent();
        }

        if (request.Status is not ("new" or "accepted"))
        {
            return this.Conflict(Text.L(
                $"这份申请是「{RequestRules.StatusText(request.Status).Zh}」，不能再取消。有问题请直接联系车主。",
                $"This request is \"{RequestRules.StatusText(request.Status).En}\" and can't be cancelled. Please contact the owner."));
        }

        if (await db.Handovers.AnyAsync(h => h.RequestId == request.Id, cancellationToken))
        {
            return this.Conflict(Text.L("已经开始交车，不能在网上取消，请直接联系车主。", "The handover has started, so it can't be cancelled online. Please contact the owner."));
        }

        request.Status = "withdrawn";
        request.DecidedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        log.LogInformation("Rental request {Reference} withdrawn by the renter", request.Reference);
        return new RenterRequestViewDto(request.Id, request.Reference, request.Status, RequestRules.StatusText(request.Status).ToString(), request.Intent!,
            request.Licence?.TranslationIncluded == true ? request.Licence.TranslationRef ?? "" : null,
            request.Licence is { IsLicence: true, Expiry: null });
    }

    /// <summary>
    /// 租户下载或打印了合同（带 secret）：记下时间，这次租赁进入车主的登记簿。只记第一次；取消、婉拒的不记。
    /// </summary>
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.Cancel)]
    [HttpPost("api/cars/{carId}/requests/{requestId:guid}/contract-downloaded")]
    public async Task<IActionResult> RenterDownloadedContract(string carId, Guid requestId, CancellationToken cancellationToken)
    {
        var request = await db.RentalRequests.FirstOrDefaultAsync(r => r.Id == requestId && r.CarId == carId, cancellationToken);
        if (request is null || !SameSecret(request.Secret, Request.Headers["X-Request-Secret"].ToString()))
        {
            return NotFound();
        }

        await MarkDownloadedAsync(request, cancellationToken);
        return NoContent();
    }

    // ---------- 车主 ----------

    /// <summary>车主下载或打印了合同：同上，这次租赁进入登记簿。</summary>
    [HttpPost("api/owner/requests/{requestId:guid}/contract-downloaded")]
    public async Task<IActionResult> OwnerDownloadedContract(Guid requestId, CancellationToken cancellationToken)
    {
        var request = await Mine().FirstOrDefaultAsync(r => r.Id == requestId && r.Status != "draft", cancellationToken);
        if (request is null)
        {
            return NotFound();
        }

        await MarkDownloadedAsync(request, cancellationToken);
        return NoContent();
    }

    /// <summary>不进登记簿的状态：草稿、婉拒、车主取消、租户取消。</summary>
    private static readonly string[] NotHired = ["draft", "declined", "cancelled", "withdrawn"];

    private async Task MarkDownloadedAsync(RentalRequest request, CancellationToken cancellationToken)
    {
        if (request.ContractDownloadedAt is not null || NotHired.Contains(request.Status))
        {
            return;
        }

        request.ContractDownloadedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        log.LogInformation("Rental request {Reference} entered the register (contract downloaded)", request.Reference);
    }

    /// <summary>
    /// 车辆与租户登记簿：合同下载过的申请，一次一行，按取车时间排序。
    /// 登记簿记录租户的租车意愿，录入以后就一直留着：之后租户取消、车主婉拒或取消也不删，车主可以写备注说明。
    /// 还车时间：交接里有还车照片的按最后一张的时间，否则按申请里的计划时间。
    /// </summary>
    /// <summary>车主给登记簿的一行写备注（只能写已经录入登记簿的）。</summary>
    [HttpPut("api/owner/register/{requestId:guid}/note")]
    public async Task<ActionResult<HireRegisterRowDto>> SetRegisterNote(Guid requestId, RegisterNoteDto body, CancellationToken cancellationToken)
    {
        var request = await Mine().FirstOrDefaultAsync(r => r.Id == requestId && r.ContractDownloadedAt != null, cancellationToken);
        if (request is null)
        {
            return NotFound();
        }

        request.RegisterNote = string.IsNullOrWhiteSpace(body.Note) ? null : body.Note.Trim();
        await db.SaveChangesAsync(cancellationToken);
        var register = (await Register(cancellationToken)).Value!;
        return register.Rows.Single(r => r.RequestId == requestId);
    }

    [HttpGet("api/owner/register")]
    public async Task<ActionResult<HireRegisterDto>> Register(CancellationToken cancellationToken)
    {
        var owner = await db.Users.FirstAsync(u => u.Id == session.UserId, cancellationToken);
        var requests = await Mine()
            .Where(r => r.ContractDownloadedAt != null)
            .ToListAsync(cancellationToken);
        var ids = requests.Select(r => (Guid?)r.Id).ToList();
        var returns = (await db.Handovers.Where(h => ids.Contains(h.RequestId))
            .Join(db.CarPhotos.Where(p => p.Stage == "return"), h => (Guid?)h.Id, p => p.HandoverId, (h, p) => new { h.RequestId, p.CreatedAt })
            .ToListAsync(cancellationToken))
            .GroupBy(x => x.RequestId!.Value)
            .ToDictionary(g => g.Key, g => g.Max(x => x.CreatedAt));

        var rows = requests
            .Where(r => r.Intent is not null)
            .OrderBy(r => r.Intent!.Start, StringComparer.Ordinal).ThenBy(r => r.Intent!.StartTime, StringComparer.Ordinal)
            .Select(r =>
            {
                var i = r.Intent!;
                var returned = returns.TryGetValue(r.Id, out var at);
                var local = TimeZoneInfo.ConvertTime(at, BusinessDate.Zone);
                return new HireRegisterRowDto(
                    r.Id, r.Reference, r.Status, RequestRules.StatusText(r.Status).ToString(), r.Car.Make, r.Car.Model, r.Car.Plate,
                    i.Start, i.StartTime, i.HirerName, i.HirerAddress,
                    returned ? local.ToString("yyyy-MM-dd") : i.End, returned ? local.ToString("HH:mm") : i.EndTime, returned, r.RegisterNote);
            })
            .ToList();
        var name = string.IsNullOrWhiteSpace(owner.TradingName) ? owner.FullName : $"{owner.FullName} ({owner.TradingName})";
        return new HireRegisterDto(name, owner.TslNumber, rows);
    }

    [HttpGet("api/owner/requests")]
    public async Task<ActionResult<List<RentalRequestSummaryDto>>> List(CancellationToken cancellationToken)
    {
        var requests = await Mine().Where(r => r.Status != "draft").OrderByDescending(r => r.SubmittedAt).ToListAsync(cancellationToken);
        var levels = await LevelsAsync(requests, cancellationToken);
        return requests.Select(r => Summary(r, levels.GetValueOrDefault(r.Id))).ToList();
    }

    [HttpGet("api/owner/requests/{requestId:guid}")]
    public async Task<ActionResult<RentalRequestDto>> Get(Guid requestId, CancellationToken cancellationToken)
    {
        var request = await Mine().FirstOrDefaultAsync(r => r.Id == requestId && r.Status != "draft", cancellationToken);
        return request is null ? NotFound() : await DetailAsync(request, cancellationToken);
    }

    /// <summary>
    /// 车主改状态：new → accepted / declined；accepted → completed / no_show / cancelled；declined → accepted。
    /// 接受时按驾照号码建立或更新租户；没来取车自动记一条 no_show。
    /// </summary>
    [HttpPut("api/owner/requests/{requestId:guid}/status")]
    public async Task<ActionResult<RentalRequestDto>> SetStatus(Guid requestId, UpdateRequestStatusDto body, CancellationToken cancellationToken)
    {
        var request = await Mine().FirstOrDefaultAsync(r => r.Id == requestId && r.Status != "draft", cancellationToken);
        if (request is null)
        {
            return NotFound();
        }

        var allowed = request.Status switch
        {
            "new" => new[] { "accepted", "declined" },
            "accepted" => ["completed", "no_show", "cancelled", "declined"],
            "declined" => ["accepted"],
            "cancelled" => ["accepted"],
            _ => []
        };
        if (!allowed.Contains(body.Status))
        {
            return this.Invalid(Text.L(
                $"「{RequestRules.StatusText(request.Status).Zh}」的申请不能改成「{RequestRules.StatusText(body.Status).Zh}」。",
                $"A request that is \"{RequestRules.StatusText(request.Status).En}\" can't become \"{RequestRules.StatusText(body.Status).En}\"."));
        }

        request.Status = body.Status;
        request.DecidedAt = DateTimeOffset.UtcNow;
        if (body.Note is not null)
        {
            request.OwnerNote = body.Note.Trim();
        }

        if (body.Status == "accepted" && request.Intent is { } intent)
        {
            request.RenterId = (await UpsertRenterAsync(intent, request.Licence, cancellationToken)).Id;
        }

        if (body.Status == "no_show" && request.RenterId is Guid renterId &&
            !await db.RenterRecords.AnyAsync(x => x.RequestId == request.Id && x.Kind == "no_show", cancellationToken))
        {
            db.RenterRecords.Add(new RenterRecord
            {
                Id = Guid.NewGuid(), RenterId = renterId, RequestId = request.Id, CarId = request.CarId, OwnerId = session.UserId!.Value,
                Kind = "no_show", Note = request.OwnerNote, CreatedAt = DateTimeOffset.UtcNow
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(request, cancellationToken);
    }

    /// <summary>从申请开始交接拍照：建一次交接，租户姓名取主驾驶人。</summary>
    [HttpPost("api/owner/requests/{requestId:guid}/handover")]
    public async Task<ActionResult<RentalRequestDto>> StartHandover(Guid requestId, CancellationToken cancellationToken)
    {
        var request = await Mine().FirstOrDefaultAsync(r => r.Id == requestId && r.Status == "accepted", cancellationToken);
        if (request?.Intent is not { } intent)
        {
            return NotFound();
        }

        if (!await db.Handovers.AnyAsync(h => h.RequestId == request.Id, cancellationToken))
        {
            db.Handovers.Add(new Handover
            {
                Id = Guid.NewGuid(), CarId = request.CarId, RequestId = request.Id, CreatedAt = DateTimeOffset.UtcNow,
                RenterName = intent.DriverIsHirer ? intent.HirerName : intent.DriverName
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        return await DetailAsync(request, cancellationToken);
    }

    /// <summary>驾照文件（只有这台车的车主能看），index 从 0 起。</summary>
    [HttpGet("api/owner/requests/{requestId:guid}/licence/{index:int}")]
    public async Task<IActionResult> LicenceFile(Guid requestId, int index, CancellationToken cancellationToken)
    {
        var request = await Mine().FirstOrDefaultAsync(r => r.Id == requestId, cancellationToken);
        if (request is null || index < 0 || index >= request.LicenceFiles.Count)
        {
            return NotFound();
        }

        return this.StoredFile(files, request.LicenceFiles[index], "private, no-store");
    }

    // ---------- 内部 ----------

    private IQueryable<RentalRequest> Mine()
    {
        var ownerId = session.UserId ?? Guid.Empty;
        return db.RentalRequests.Include(r => r.Car).ThenInclude(c => c.Owner).Where(r => r.Car.OwnerId == ownerId);
    }

    private static bool SameSecret(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b ?? ""));

    private static RentalIntent Trim(RentalIntent i) => i with
    {
        Route = i.Route.Trim(), HirerName = i.HirerName.Trim(), HirerAddress = i.HirerAddress.Trim(), HirerNzAddress = i.HirerNzAddress.Trim(),
        HirerPhone = i.HirerPhone.Trim(), HirerEmail = i.HirerEmail.Trim(), DriverName = i.DriverName.Trim(), DriverAddress = i.DriverAddress.Trim(),
        DriverPhone = i.DriverPhone.Trim(), LicenceNo = i.LicenceNo.Trim(), LicenceCountry = i.LicenceCountry.Trim(), LicenceClass = i.LicenceClass.Trim(),
        LicenceYears = i.LicenceYears.Trim(), OtherDrivers = i.OtherDrivers.Trim()
    };

    private async Task<string> NewReferenceAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            var reference = RequestRules.NewReference();
            if (!await db.RentalRequests.AnyAsync(r => r.Reference == reference, cancellationToken))
            {
                return reference;
            }
        }
    }

    private async Task DeleteStaleDraftsAsync(CancellationToken cancellationToken)
    {
        var cutoff = DateTimeOffset.UtcNow - DraftLife;
        var stale = await db.RentalRequests.Where(r => r.Status == "draft" && r.CreatedAt < cutoff).ToListAsync(cancellationToken);
        foreach (var r in stale)
        {
            files.DeleteFolder($"files/requests/{r.Id:N}");
        }

        db.RentalRequests.RemoveRange(stale);
    }

    /// <summary>接受申请时：在租户库里找这个人（同一本驾照，或姓名 + 生日），找不到就新建；这本驾照记到这个人名下。</summary>
    private async Task<Renter> UpsertRenterAsync(RentalIntent intent, LicenceReading? licence, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var renter = (await matcher.FindAsync(intent, licence, cancellationToken))?.Renter;
        if (renter is null)
        {
            renter = new Renter { Id = Guid.NewGuid(), CreatedAt = now };
            db.Renters.Add(renter);
        }

        var key = RequestRules.LicenceKey(intent.LicenceCountry, intent.LicenceNo);
        var expiry = DateOnly.TryParse(intent.LicenceExpiry, out var exp) ? exp : (DateOnly?)null;
        var held = renter.Licences.FirstOrDefault(l => l.LicenceKey == key);
        if (held is null)
        {
            // 显式 Add：已有租户的集合里加一个带 Id 的新对象，EF 会当成已有的行去 UPDATE
            var added = new RenterLicence
            {
                Id = Guid.NewGuid(), RenterId = renter.Id, LicenceKey = key, Country = intent.LicenceCountry, Number = intent.LicenceNo, Expiry = expiry, CreatedAt = now
            };
            db.RenterLicences.Add(added);
            if (!renter.Licences.Contains(added))
            {
                renter.Licences.Add(added);
            }
        }
        else
        {
            held.Expiry = expiry ?? held.Expiry;
        }

        var driverIsHirer = intent.DriverIsHirer;
        renter.FullName = driverIsHirer ? intent.HirerName : intent.DriverName;
        renter.LicenceNumber = intent.LicenceNo;
        renter.LicenceCountry = intent.LicenceCountry;
        renter.Dob = DateOnly.TryParse(intent.Dob, out var dob) ? dob : renter.Dob;
        renter.LicenceExpiry = expiry;
        renter.Phone = driverIsHirer ? intent.HirerPhone : intent.DriverPhone is { Length: > 0 } p ? p : intent.HirerPhone;
        renter.Email = intent.HirerEmail;
        renter.Address = driverIsHirer ? intent.HirerAddress : intent.DriverAddress is { Length: > 0 } a ? a : intent.HirerAddress;
        renter.UpdatedAt = now;
        return renter;
    }

    /// <summary>申请对上的租户：已关联的（接受过），或在租户库里按驾照 / 姓名 + 生日找到的。</summary>
    private async Task<RenterMatch?> MatchAsync(RentalRequest r, CancellationToken cancellationToken)
    {
        if (r.RenterId is Guid id && await db.Renters.Include(x => x.Licences).FirstOrDefaultAsync(x => x.Id == id, cancellationToken) is { } linked)
        {
            var key = r.Intent is null ? "" : RequestRules.LicenceKey(r.Intent.LicenceCountry, r.Intent.LicenceNo);
            return new RenterMatch(linked, linked.Licences.Any(l => l.LicenceKey == key) ? "licence" : "name_dob");
        }

        return r.Intent is null ? null : await matcher.FindAsync(r.Intent, r.Licence, cancellationToken);
    }

    /// <summary>每份申请对上的租户的可靠程度。</summary>
    private async Task<Dictionary<Guid, string>> LevelsAsync(List<RentalRequest> requests, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, string>();
        foreach (var r in requests)
        {
            if (await MatchAsync(r, cancellationToken) is { } match)
            {
                var records = await db.RenterRecords.Where(x => x.RenterId == match.Renter.Id).ToListAsync(cancellationToken);
                result[r.Id] = RequestRules.Reliability(records).Level;
            }
        }

        return result;
    }

    private static RequestCheckDto Dto(RequestCheck c) => new(c.Code, c.Level, c.Text.ToString());

    private static RentalRequestSummaryDto Summary(RentalRequest r, string? renterLevel)
    {
        var i = r.Intent;
        var worst = r.Checks.Any(c => c.Level == "bad") ? "bad" : r.Checks.Any(c => c.Level == "warn") ? "warn" : "ok";
        return new RentalRequestSummaryDto(
            r.Id, r.Reference, r.CarId, r.Car.Name, r.Status, RequestRules.StatusText(r.Status).ToString(),
            i?.HirerName ?? "", i?.Start ?? "", i?.End ?? "", r.Days, r.Total, r.SubmittedAt, worst, renterLevel);
    }

    private async Task<RentalRequestDto> DetailAsync(RentalRequest r, CancellationToken cancellationToken)
    {
        var match = await MatchAsync(r, cancellationToken);
        RenterSummaryDto? renterDto = null;
        string? matchNote = null;
        if (match is not null)
        {
            var records = await db.RenterRecords.Where(x => x.RenterId == match.Renter.Id).ToListAsync(cancellationToken);
            renterDto = RentersController.Summary(match.Renter, records);
            if (match.How == "name_dob")
            {
                var others = string.Join(Text.L("、", ", "), match.Renter.Licences.Select(l => $"{l.Country} {l.Number}"));
                matchNote = Text.L(
                    $"这次用的驾照和以前不同，按姓名和出生日期认出是同一个人（以前用过：{others}）。请当面核对。",
                    $"A different licence from before; matched as the same person by name and date of birth (previously: {others}). Check in person.");
            }
        }

        var hints = r.Intent is null ? [] : await matcher.HintsAsync(r.Intent, match?.Renter.Id, cancellationToken);
        var possible = new List<RenterHintDto>();
        foreach (var h in hints)
        {
            var records = await db.RenterRecords.Where(x => x.RenterId == h.Renter.Id).ToListAsync(cancellationToken);
            possible.Add(new RenterHintDto(RentersController.Summary(h.Renter, records), h.Why, h.Why == "phone"
                ? Text.L("电话号码和这位租户一样，但姓名或出生日期不同：可能是同一个人，请核对。", "Same phone number as this renter but a different name or date of birth: possibly the same person, please check.")
                : Text.L("邮箱和这位租户一样，但姓名或出生日期不同：可能是同一个人，请核对。", "Same email as this renter but a different name or date of birth: possibly the same person, please check.")));
        }

        var handover = await db.Handovers.Where(h => h.RequestId == r.Id).Select(h => (Guid?)h.Id).FirstOrDefaultAsync(cancellationToken);
        var recorded = await db.RenterRecords.AnyAsync(x => x.RequestId == r.Id && x.Kind == "rental", cancellationToken);
        return new RentalRequestDto(
            Summary(r, renterDto?.Level), r.Intent!, r.Licence, r.LicenceError?.ToString(),
            r.Licence?.Problems.Select(p => RequestRules.LicenceProblem(p).ToString()).ToList() ?? [],
            r.LicenceFiles.Select((f, n) => new LicenceFileDto($"/api/owner/requests/{r.Id}/licence/{n}", f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))).ToList(),
            r.Checks.Select(Dto).ToList(), r.OwnerNote, renterDto, r.RenterId is not null, handover, recorded, match?.How, matchNote, possible);
    }
}
