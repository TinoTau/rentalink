using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rentalink.Api.Data;
using Rentalink.Api.DTOs;
using Rentalink.Api.Models;
using Rentalink.Api.Services;

namespace Rentalink.Api.Controllers;

/// <summary>
/// 租户库（车主用）。本网站的车主共享：每个车主都能看到所有租户和所有用车记录（谁记的、哪台车），
/// 只能给自己的车记、只能删自己记的。租户在提交申请时同意过。
/// </summary>
[ApiController]
public class RentersController(RentalinkDbContext db, AuthSession session) : ControllerBase
{
    [HttpGet("api/owner/renters")]
    public async Task<ActionResult<List<RenterSummaryDto>>> List(CancellationToken cancellationToken)
    {
        var renters = await db.Renters.OrderByDescending(r => r.UpdatedAt).ToListAsync(cancellationToken);
        var records = await db.RenterRecords.ToListAsync(cancellationToken);
        return renters.Select(r => Summary(r, records.Where(x => x.RenterId == r.Id).ToList())).ToList();
    }

    [HttpGet("api/owner/renters/{renterId:guid}")]
    public async Task<ActionResult<RenterDto>> Get(Guid renterId, CancellationToken cancellationToken)
    {
        var renter = await db.Renters.Include(r => r.Licences).FirstOrDefaultAsync(r => r.Id == renterId, cancellationToken);
        return renter is null ? NotFound() : await DetailAsync(renter, cancellationToken);
    }

    /// <summary>记一次用车（rental）、没来取车（no_show）或备注（note）。只能记自己的车。</summary>
    [HttpPost("api/owner/renters/{renterId:guid}/records")]
    public async Task<ActionResult<RenterDto>> AddRecord(Guid renterId, NewRenterRecordDto body, CancellationToken cancellationToken)
    {
        var renter = await db.Renters.Include(r => r.Licences).FirstOrDefaultAsync(r => r.Id == renterId, cancellationToken);
        var ownerId = session.UserId!.Value;
        if (renter is null)
        {
            return NotFound();
        }

        if (!await db.Cars.AnyAsync(c => c.Id == body.CarId && c.OwnerId == ownerId, cancellationToken))
        {
            return this.Invalid(Text.L("只能给自己的车记用车情况。", "You can only add records for your own cars."));
        }

        if (body.Kind is not ("rental" or "no_show" or "note") ||
            (body.Damage is not null && !RequestRules.Damages.Contains(body.Damage)) ||
            (body.Payment is not null && !RequestRules.Payments.Contains(body.Payment)) ||
            (body.Fines is not null && !RequestRules.FineStates.Contains(body.Fines)))
        {
            return this.Invalid(Text.L("记录的选项不对。", "Invalid record options."));
        }

        if (body.Kind == "note" && body.Note.Trim().Length == 0)
        {
            return this.Invalid(Text.L("请写备注内容。", "Please write the note."));
        }

        if (body.RequestId is Guid requestId)
        {
            var request = await db.RentalRequests.FirstOrDefaultAsync(r => r.Id == requestId && r.CarId == body.CarId, cancellationToken);
            if (request is null || request.RenterId != renterId)
            {
                return this.Invalid(Text.L("这份申请不是这位租户在这台车上的。", "That request isn't this renter's request for this car."));
            }

            if (body.Kind == "rental" && await db.RenterRecords.AnyAsync(x => x.RequestId == requestId && x.Kind == "rental", cancellationToken))
            {
                return this.Conflict(Text.L("这次租车已经记过了。", "This rental already has a record."));
            }

            if (body.Kind == "rental" && request.Status == "accepted")
            {
                request.Status = "completed";
                request.DecidedAt = DateTimeOffset.UtcNow;
            }
        }

        var rental = body.Kind == "rental";
        db.RenterRecords.Add(new RenterRecord
        {
            Id = Guid.NewGuid(), RenterId = renterId, RequestId = body.RequestId, CarId = body.CarId, OwnerId = ownerId, Kind = body.Kind,
            OnTime = rental ? body.OnTime : null, Damage = rental ? body.Damage : null, FuelOk = rental ? body.FuelOk : null,
            CleanOk = rental ? body.CleanOk : null, Payment = rental ? body.Payment : null, Fines = rental ? body.Fines : null,
            Rating = rental ? body.Rating : null, Note = body.Note.Trim(), CreatedAt = DateTimeOffset.UtcNow
        });
        renter.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(renter, cancellationToken);
    }

    [HttpDelete("api/owner/renters/{renterId:guid}/records/{recordId:guid}")]
    public async Task<ActionResult<RenterDto>> DeleteRecord(Guid renterId, Guid recordId, CancellationToken cancellationToken)
    {
        var record = await db.RenterRecords.Include(x => x.Renter).ThenInclude(r => r.Licences).FirstOrDefaultAsync(x => x.Id == recordId && x.RenterId == renterId, cancellationToken);
        if (record is null)
        {
            return NotFound();
        }

        if (record.OwnerId != session.UserId)
        {
            return this.Forbidden(Text.L("只能删除自己记的。", "You can only delete your own records."));
        }

        db.RenterRecords.Remove(record);
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(record.Renter, cancellationToken);
    }

    public static RenterSummaryDto Summary(Renter r, IReadOnlyList<RenterRecord> records)
    {
        var (level, reasons) = RequestRules.Reliability(records);
        return new RenterSummaryDto(
            r.Id, r.FullName, r.LicenceCountry, r.LicenceNumber, level, RequestRules.ReliabilityText(level).ToString(),
            reasons.Select(x => x.ToString()).ToList(), records.Count(x => x.Kind == "rental"),
            records.Count == 0 ? null : records.Max(x => x.CreatedAt));
    }

    private async Task<RenterDto> DetailAsync(Renter renter, CancellationToken cancellationToken)
    {
        var ownerId = session.UserId;
        var records = await db.RenterRecords.Include(x => x.Owner).Where(x => x.RenterId == renter.Id)
            .OrderByDescending(x => x.CreatedAt).ToListAsync(cancellationToken);
        var requests = await db.RentalRequests.Include(r => r.Car).Where(r => r.RenterId == renter.Id)
            .OrderByDescending(r => r.SubmittedAt).ToListAsync(cancellationToken);
        var carIds = records.Select(x => x.CarId).Distinct().ToList();
        var cars = await db.Cars.Where(c => carIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        var references = requests.ToDictionary(r => r.Id, r => r.Reference);
        return new RenterDto(
            Summary(renter, records), renter.Dob?.ToString("yyyy-MM-dd"), renter.LicenceExpiry?.ToString("yyyy-MM-dd"),
            renter.Phone, renter.Email, renter.Address,
            renter.Licences.OrderBy(l => l.CreatedAt).Select(l => new RenterLicenceDto(l.Country, l.Number, l.Expiry?.ToString("yyyy-MM-dd"))).ToList(),
            requests.Select(r => new RenterRequestDto(
                r.Id, r.Reference, r.Car.Name, r.Intent?.Start ?? "", r.Intent?.End ?? "", r.Status, RequestRules.StatusText(r.Status).ToString(),
                r.Car.OwnerId == ownerId)).ToList(),
            records.Select(x => new RenterRecordDto(
                x.Id, x.Kind, x.CarId, cars.GetValueOrDefault(x.CarId, x.CarId), x.Owner.Name, x.OwnerId == ownerId,
                x.RequestId is Guid id ? references.GetValueOrDefault(id) : null,
                x.OnTime, x.Damage, x.FuelOk, x.CleanOk, x.Payment, x.Fines, x.Rating, x.Note, x.CreatedAt)).ToList());
    }
}
