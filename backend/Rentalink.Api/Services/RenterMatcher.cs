using Microsoft.EntityFrameworkCore;
using Rentalink.Api.Data;
using Rentalink.Api.Models;

namespace Rentalink.Api.Services;

/// <summary>租户库里对上的人。How：licence（同一本驾照）或 name_dob（换了驾照，姓名和出生日期都一样）。</summary>
public sealed record RenterMatch(Renter Renter, string How);

/// <summary>可能是同一个人（姓名或生日对不上，所以不合并，只提醒车主）：Why 是 phone 或 email。</summary>
public sealed record RenterHint(Renter Renter, string Why);

/// <summary>
/// 在租户库里找申请人，防止换一本驾照来租就「洗白」以前的记录：
/// 1. 同一本驾照（签发地 + 号码）；
/// 2. 换了驾照：出生日期相同，且姓名对得上（不管大小写、姓名顺序、拼音连写；驾照照片读出的姓名和表格里填的都试）——算同一个人；
/// 3. 姓名或生日对不上、但电话或邮箱和库里某人一样：只提醒车主「可能是同一个人」，由车主判断。
/// </summary>
public sealed class RenterMatcher(RentalinkDbContext db)
{
    public async Task<RenterMatch?> FindAsync(RentalIntent intent, LicenceReading? licence, CancellationToken cancellationToken)
    {
        var key = RequestRules.LicenceKey(intent.LicenceCountry, intent.LicenceNo);
        var byLicence = await db.Renters.Include(r => r.Licences)
            .FirstOrDefaultAsync(r => r.Licences.Any(l => l.LicenceKey == key), cancellationToken);
        if (byLicence is not null)
        {
            return new RenterMatch(byLicence, "licence");
        }

        var dobs = new[] { intent.Dob, licence?.Dob }.Select(d => DateOnly.TryParse(d, out var x) ? x : (DateOnly?)null).OfType<DateOnly>().Distinct().ToList();
        if (dobs.Count == 0)
        {
            return null;
        }

        var names = Names(intent, licence);
        var sameDob = await db.Renters.Include(r => r.Licences).Where(r => r.Dob != null && dobs.Contains(r.Dob.Value)).ToListAsync(cancellationToken);
        var byName = sameDob.FirstOrDefault(r => names.Any(n => RequestRules.SameName(n, r.FullName)));
        return byName is null ? null : new RenterMatch(byName, "name_dob");
    }

    /// <summary>电话或邮箱和库里某人一样、但不是 <paramref name="except"/>（已经对上的那个人）。</summary>
    public async Task<List<RenterHint>> HintsAsync(RentalIntent intent, Guid? except, CancellationToken cancellationToken)
    {
        var phone = Phone(intent.HirerPhone);
        var driverPhone = Phone(intent.DriverPhone);
        var email = intent.HirerEmail.Trim().ToLowerInvariant();
        var all = await db.Renters.Include(r => r.Licences).Where(r => r.Id != except).ToListAsync(cancellationToken);
        var hints = new List<RenterHint>();
        foreach (var r in all)
        {
            var p = Phone(r.Phone);
            if (p.Length >= 7 && (p == phone || p == driverPhone))
            {
                hints.Add(new RenterHint(r, "phone"));
            }
            else if (email.Length > 3 && r.Email.Trim().ToLowerInvariant() == email)
            {
                hints.Add(new RenterHint(r, "email"));
            }
        }

        return hints;
    }

    /// <summary>主驾驶人的名字：表格里填的，以及驾照照片读出的（「名 姓」和证件上的写法）。</summary>
    private static List<string> Names(RentalIntent intent, LicenceReading? licence)
    {
        var names = new List<string> { intent.DriverIsHirer ? intent.HirerName : intent.DriverName };
        if (licence?.FullName is { } full)
        {
            names.Add(full);
        }

        if (licence is { GivenNames: { } given, Surname: { } surname })
        {
            names.Add($"{given} {surname}");
        }

        return names.Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
    }

    /// <summary>电话只比数字的最后 8 位（+64 21…、021… 算同一个号码）。</summary>
    public static string Phone(string? phone)
    {
        var digits = new string((phone ?? "").Where(char.IsDigit).ToArray());
        return digits.Length > 8 ? digits[^8..] : digits;
    }
}
