using Rentalink.Api.Models;

namespace Rentalink.Api.Services;

/// <summary>一项到期资料的状态。state：ok、soon（30 天内到期 / RUC 剩不到 1,000 km）、expired、missing。</summary>
public sealed record ComplianceItem(string Key, string Label, string State, DateOnly? Expiry, string Detail);

/// <summary>
/// 上架前必须有效的资料：TSL、Rego、WOF、承保出租用途的保单；柴油车另有 RUC。
/// 车主页面据此提醒重拍；有一项过期或缺失，车辆就不在租户列表里显示。
/// </summary>
public static class Compliance
{
    public const int SoonDays = 30;
    public const int RucSoonKm = 1000;

    private static string PolicyLabel => Text.L("保单", "Insurance");

    public static List<ComplianceItem> Check(Car car, User owner)
    {
        var today = BusinessDate.Today;
        var items = new List<ComplianceItem>
        {
            ByDate("tsl", Text.L("TSL 证书", "TSL certificate"), owner.TslNumber.Length > 0, owner.TslExpiry, today, missingDetail: Text.L("请上传 TSL 证书。", "Please upload the TSL certificate.")),
            ByDate("rego", "Rego", car.RegoExpiry is not null, car.RegoExpiry, today),
            ByDate("wof", car.FitnessType ?? "WOF / COF", car.WofExpiry is not null, car.WofExpiry, today),
            Policy(car, today)
        };
        if (car.RucUntilKm is int rucKm)
        {
            items.Add(Ruc(rucKm, car.OdometerKm));
        }

        if (car.NextServiceDate is not null || car.NextServiceKm is not null)
        {
            items.Add(Service(car, today));
        }

        return items;
    }

    /// <summary>租户能不能在列表里看到这辆车。</summary>
    public static bool Visible(Car car, User owner) =>
        car.Listed && Check(car, owner).All(item => item.State is "ok" or "soon" || item.Key == Reminder);

    /// <summary>保养只提醒车主，不影响上架。</summary>
    public const string Reminder = "service";

    /// <summary>下次保养：日期和里程哪个先到算哪个；30 天内或 1,000 km 内提醒。</summary>
    private static ComplianceItem Service(Car car, DateOnly today)
    {
        var label = Text.L("保养", "Service");
        var parts = new List<string>();
        if (car.NextServiceDate is DateOnly date)
        {
            parts.Add(date.ToString("yyyy-MM-dd"));
        }

        if (car.NextServiceKm is int km)
        {
            parts.Add($"{km:N0} km");
        }

        var due = string.Join(Text.L(" 或 ", " or "), parts);
        var days = car.NextServiceDate is DateOnly d ? d.DayNumber - today.DayNumber : int.MaxValue;
        var left = car.NextServiceKm is int k && car.OdometerKm is int odo ? k - odo : int.MaxValue;
        if (days < 0 || left < 0)
        {
            return new(Reminder, label, "expired", car.NextServiceDate, Text.L($"已到保养时间（{due}），保养后请拍新的保养贴纸。", $"Service is due ({due}). After servicing, shoot the new service sticker."));
        }

        var leftText = left == int.MaxValue ? "" : Text.L($"，还剩 {left:N0} km", $", {left:N0} km to go");
        return days <= SoonDays || left < RucSoonKm
            ? new(Reminder, label, "soon", car.NextServiceDate, Text.L($"快到保养了：{due}{leftText}。", $"Service due soon: {due}{leftText}."))
            : new(Reminder, label, "ok", car.NextServiceDate, Text.L($"下次保养：{due}{leftText}", $"Next service: {due}{leftText}"));
    }

    private static ComplianceItem ByDate(string key, string label, bool present, DateOnly? expiry, DateOnly today, string? missingDetail = null)
    {
        if (!present)
        {
            return new(key, label, "missing", null, missingDetail ?? Text.L($"请拍摄 {label} 标签。", $"Please shoot the {label} label."));
        }

        if (expiry is not DateOnly date)
        {
            // TSL 证书上可能没有到期日：有编号即视为有效。
            return new(key, label, "ok", null, Text.L("有效", "Valid"));
        }

        var days = date.DayNumber - today.DayNumber;
        return days switch
        {
            < 0 => new(key, label, "expired", date, Text.L($"已于 {date:yyyy-MM-dd} 到期，请更新后重新拍摄提交。", $"Expired on {date:yyyy-MM-dd}. Renew it, then shoot and submit it again.")),
            <= SoonDays => new(key, label, "soon", date, Text.L($"{date:yyyy-MM-dd} 到期（还有 {days} 天），续期后请重新拍摄提交。", $"Expires {date:yyyy-MM-dd} (in {days} days). After renewing, shoot and submit it again.")),
            _ => new(key, label, "ok", date, Text.L($"有效至 {date:yyyy-MM-dd}", $"Valid until {date:yyyy-MM-dd}"))
        };
    }

    private static ComplianceItem Policy(Car car, DateOnly today)
    {
        if (car.Insurance is null)
        {
            return new("policy", PolicyLabel, "missing", null, Text.L("请上传保单。", "Please upload the insurance policy."));
        }

        if (!car.Insurance.CoversHire)
        {
            return new("policy", PolicyLabel, "expired", car.Insurance.Expiry, Text.L("保单不承保出租用途，不能上架。请购买商业租赁险后重新上传。", "The policy doesn't cover hire, so the car can't be listed. Buy commercial rental cover and upload it again."));
        }

        if (car.Insurance.Expiry is null)
        {
            return new("policy", PolicyLabel, "missing", null, Text.L("没读到保单到期日，请在保单资料里补填。", "The policy expiry wasn't found. Please fill it in on the policy."));
        }

        return ByDate("policy", PolicyLabel, true, car.Insurance.Expiry, today);
    }

    private static ComplianceItem Ruc(int untilKm, int? odometerKm)
    {
        if (odometerKm is not int km)
        {
            return new("ruc", "RUC", "missing", null, Text.L("请拍摄仪表盘，读出当前里程。", "Please shoot the dashboard so the odometer can be read."));
        }

        var left = untilKm - km;
        return left switch
        {
            < 0 => new("ruc", "RUC", "expired", null, Text.L($"已超出 RUC（有效到 {untilKm:N0} km），请购买后重新拍摄。", $"Past the RUC (valid until {untilKm:N0} km). Buy more, then shoot it again.")),
            < RucSoonKm => new("ruc", "RUC", "soon", null, Text.L($"还剩 {left:N0} km（有效到 {untilKm:N0} km）。", $"{left:N0} km left (valid until {untilKm:N0} km).")),
            _ => new("ruc", "RUC", "ok", null, Text.L($"有效到 {untilKm:N0} km，还剩 {left:N0} km", $"Valid until {untilKm:N0} km, {left:N0} km left"))
        };
    }
}
