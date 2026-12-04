using Rentalink.Api.Services;

namespace Rentalink.Api.Models;

/// <summary>车主账户。只有车主登录；租户不注册。合同第 1 节的车主信息也存在这里。</summary>
public class User
{
    public Guid Id { get; set; }
    public string Username { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    /// <summary>页面上显示的称呼。</summary>
    public string Name { get; set; } = "";
    /// <summary>合同用的法定全名。</summary>
    public string FullName { get; set; } = "";
    public string TradingName { get; set; } = "";
    public string Address { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    /// <summary>Transport Service Licence（租赁）编号，由车主本人持有。</summary>
    public string TslNumber { get; set; } = "";
    public DateOnly? TslExpiry { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public List<Car> Cars { get; set; } = [];
}

/// <summary>地点和异地还车费（NZD），fee 为 0 表示不收。</summary>
public sealed record Place(string Zh, string En, decimal Fee);

/// <summary>保单要点，由 AI 从保单读出（中英两份）、车主确认。页码指向保单原文。英文为空时英文页面显示中文。</summary>
public sealed class InsuranceInfo
{
    public string Insurer { get; set; } = "";
    public string PolicyRef { get; set; } = "";
    public string CoverType { get; set; } = "";
    public string CoverTypeEn { get; set; } = "";
    /// <summary>是否承保有偿出租用途。不承保的车不能上架。</summary>
    public bool CoversHire { get; set; }
    public string Cover { get; set; } = "";
    public string CoverEn { get; set; } = "";
    public decimal Excess { get; set; }
    public string? ExtraExcess { get; set; }
    public string? ExtraExcessEn { get; set; }
    public string Drivers { get; set; } = "";
    public string DriversEn { get; set; } = "";
    public List<string> Exclusions { get; set; } = [];
    public List<string> ExclusionsEn { get; set; } = [];
    public DateOnly? Expiry { get; set; }
    public PolicyPages Pages { get; set; } = new(1, 1, 1, 1);
}

public sealed record PolicyPages(int Use, int Excess, int Drivers, int Exclusions);

/// <summary>
/// 车内漫游的一个机位（一段拍摄）。全景已按车身转正，yaw 0 是车头方向。
/// Depth 是深度图（PNG，毫米，红 = 高 8 位、绿 = 低 8 位）；Position 是机位在车里的位置（x 右、y 下、z 前，和深度同一单位）。
/// 详情页按位置和深度在机位之间连续走动。Label 存区域和左右（如 front_seats:left），展示时按语言取（TourRules.NodeLabel）。
/// </summary>
/// <summary>PersonYaw：拍摄者原来在的方向（度，车头 0、右为正），车主检查去人效果时直接转过去；没有人为 null。</summary>
public sealed record TourNode(string Id, string Label, string File, string? Depth, double[]? Position, bool LowLight, double? PersonYaw = null);

public class Car
{
    /// <summary>网址里用的短名，例如 vellfire。</summary>
    public string Id { get; set; } = "";
    public Guid OwnerId { get; set; }
    public User Owner { get; set; } = null!;
    /// <summary>车主选择上架。资料过期的车即使上架也不在列表里显示。</summary>
    public bool Listed { get; set; }

    public string Name { get; set; } = "";
    public string Make { get; set; } = "";
    public string Model { get; set; } = "";
    public int? Year { get; set; }
    public string Plate { get; set; } = "";
    /// <summary>SUV、MPV、小型车。</summary>
    public string Type { get; set; } = "SUV";
    public int Seats { get; set; } = 5;
    public int Bags { get; set; } = 2;
    public string Fuel { get; set; } = "";
    public string Transmission { get; set; } = "自动";
    public string Drive { get; set; } = "";
    /// <summary>没有照片时示意图用的颜色。</summary>
    /// <summary>没认出颜色前的灰色色块。</summary>
    public const string DefaultColor = "#8c8c8c";
    public string Color { get; set; } = DefaultColor;
    /// <summary>车身颜色的文字，由 AI 从正前方照片读出（中英两份）。</summary>
    public string ColorName { get; set; } = "";
    public string ColorNameEn { get; set; } = "";

    public decimal DailyRate { get; set; }
    public int MinDays { get; set; } = 1;
    public int MinAge { get; set; } = 21;
    public int MinLicenceYears { get; set; } = 1;
    public string KmIncludedZh { get; set; } = "不限";
    public string KmIncludedEn { get; set; } = "Unlimited";
    public decimal ExtraKmRate { get; set; }
    public string FuelRule { get; set; } = "满油取、满油还";
    /// <summary>油费规则、车主规则的英文。车主可以自己填；空着且配置了 AI 时，保存时自动翻译。</summary>
    public string FuelRuleEn { get; set; } = "Full to full";
    public decimal Bond { get; set; }
    public int FreeCancelDays { get; set; } = 7;
    public List<Place> Pickups { get; set; } = [];
    public List<Place> Returns { get; set; } = [];
    public List<string> Rules { get; set; } = [];
    public List<string> RulesEn { get; set; } = [];
    public bool SnowChains { get; set; }
    public string Roadside { get; set; } = "";

    public InsuranceInfo? Insurance { get; set; }
    public string? PolicyPath { get; set; }

    public DateOnly? RegoExpiry { get; set; }
    public DateOnly? WofExpiry { get; set; }
    /// <summary>挡风玻璃上的是哪种：WOF（Warrant of Fitness）或 COF（Certificate of Fitness，出租车多数是这种）。AI 从标签读出；没读到为 null（显示「WOF / COF」）。</summary>
    public string? FitnessType { get; set; }
    /// <summary>柴油车的 RUC 有效到多少公里；汽油车为空。</summary>
    public int? RucUntilKm { get; set; }
    public int? OdometerKm { get; set; }
    /// <summary>下次保养（保养贴纸）：日期和里程，到了哪个算哪个。</summary>
    public DateOnly? NextServiceDate { get; set; }
    public int? NextServiceKm { get; set; }
    public DateOnly? OdometerReadOn { get; set; }
    public string TyrePressure { get; set; } = "";

    public int TourVersion { get; set; }
    public List<TourNode> TourNodes { get; set; } = [];
    public List<string> TourWarnings { get; set; } = [];
    /// <summary>正在用所有通过的拍摄重新生成漫游（几分钟）。</summary>
    public bool TourBuilding { get; set; }
    /// <summary>上次生成漫游失败的原因，中英两份。</summary>
    public LocalText? TourError { get; set; }

    /// <summary>车外 360（绕车一圈的视频 → 等角度的一组画面）。版本号每次重新生成加一，0 表示还没有。</summary>
    public int SpinVersion { get; set; }
    public int SpinFrames { get; set; }
    public int SpinWidth { get; set; }
    public int SpinHeight { get; set; }
    /// <summary>往左拖是下一张（由拍摄时绕车的方向决定），拖动时车身跟着手指转。</summary>
    public bool SpinDragLeftNext { get; set; } = true;
    public List<string> SpinWarnings { get; set; } = [];
    public bool SpinBuilding { get; set; }
    public LocalText? SpinError { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// 登记资料的一次拍摄：照片或 PDF，加上 AI 读出的字段。同一种资料以最新一次为准。
/// 车辆资料 CarId 有值；车主本人的资料（TSL）CarId 为空。
/// </summary>
public class CarDocument
{
    public Guid Id { get; set; }
    public Guid OwnerId { get; set; }
    public string? CarId { get; set; }
    public string Kind { get; set; } = "";
    public string FilePath { get; set; } = "";
    /// <summary>recognized（AI 已读，待确认）、manual（没有 AI，手动填写）、confirmed（车主已确认）。</summary>
    public string Status { get; set; } = "";
    public Dictionary<string, string?> Fields { get; set; } = [];
    /// <summary>AI 没读出来、读得不确定时给车主的说明（中英两份，按看的人的语言显示）。</summary>
    public LocalText? Error { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ConfirmedAt { get; set; }
}

/// <summary>
/// 车外引导拍照的一张照片。stage：listing（车主登记，详情页展示）、pickup（取车）、return（还车）。
/// 同一 stage、同一角度以最新一张为准。
/// </summary>
public class CarPhoto
{
    public Guid Id { get; set; }
    public string CarId { get; set; } = "";
    public Guid? HandoverId { get; set; }
    public string Stage { get; set; } = "";
    public string Angle { get; set; } = "";
    public string FilePath { get; set; } = "";
    /// <summary>pass、retake（需要重拍）、unchecked（没有配置 AI，未检查）。</summary>
    public string Verdict { get; set; } = "";
    /// <summary>要重拍的原因（中英两份，按看的人的语言显示）。</summary>
    public LocalText? Reason { get; set; }
    /// <summary>仪表盘读数：odometerKm、fuel、warnings。其他角度为空。</summary>
    public Dictionary<string, string?> Readings { get; set; } = [];
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>一次租赁的交接：取车、还车各拍一组照片，用于对照追责。打开链接即可拍照，租户不登录。</summary>
public class Handover
{
    public Guid Id { get; set; }
    public string CarId { get; set; } = "";
    public Car Car { get; set; } = null!;
    public string RenterName { get; set; } = "";
    /// <summary>从哪份租车申请开始的交接（车主在申请页点「开始交接」）；手动建的为 null。</summary>
    public Guid? RequestId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>车内全景的一段拍摄。一辆车可以有任意多段；拍的是哪个位置由 AI 判断（Zone），在车里的具体位置由生成漫游时算出。</summary>
public class TourCapture
{
    public Guid Id { get; set; }
    public string CarId { get; set; } = "";
    /// <summary>AI 判断的区域：front_seats、second_row、third_row、boot；判断不出为 null。</summary>
    public string? Zone { get; set; }
    /// <summary>区域是车主手动改的：生成漫游前的「每个车窗一段」核对不再动它。</summary>
    public bool ZoneByOwner { get; set; }
    public string FileName { get; set; } = "";
    /// <summary>queued、processing、done、failed。</summary>
    public string Status { get; set; } = "";
    /// <summary>processing 时的阶段代码：stitching、reviewing（文字见 TourRules.Stages）。</summary>
    public string? Stage { get; set; }
    /// <summary>done 时的结论：pass 或 retake。</summary>
    public string? Verdict { get; set; }
    public List<TourProblem> Problems { get; set; } = [];
    public DateTimeOffset? CapturedAt { get; set; }
    public TourChoice? Chosen { get; set; }
    /// <summary>failed 时的原因（找不到 Python、处理出错、AI 出错），中英两份。</summary>
    public LocalText? Error { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>重拍原因。展示时按 Code 取当前语言的文字（TourRules.Messages），Message 是存档用的中文。</summary>
public sealed record TourProblem(string Code, string Message);

/// <summary>
/// 这段拍摄选出的画面：已按重力转水平的全景图、车头方向、拍摄者范围（[方位角起, 方位角止, 俯仰角下, 俯仰角上]，度；没有为 null）和曝光。
/// </summary>
/// <summary>ZoneVotes：几帧里 AI 各判成哪个区域（「每个车窗一段」核对时用来决定哪段换排）；旧数据为 null。</summary>
public sealed record TourChoice(string Image, double WindscreenYaw, double[]? Person, double Exposure, Dictionary<string, int>? ZoneVotes = null);

/// <summary>
/// 租户（租车的人）。一个人可以有几本驾照（例如新西兰驾照和中国驾照，见 <see cref="RenterLicence"/>）：
/// 先按驾照「签发地 + 号码」认人，对不上再按「姓名 + 出生日期」认，换一本驾照来租也会对上以前的记录（见 RenterMatcher）。
/// 车主接受租车申请时建立或更新；本网站的车主之间共享（租户提交申请时同意过）。
/// LicenceNumber / LicenceCountry / LicenceExpiry 是最近一次用的驾照。
/// </summary>
public class Renter
{
    public Guid Id { get; set; }
    public List<RenterLicence> Licences { get; set; } = [];
    public string FullName { get; set; } = "";
    public DateOnly? Dob { get; set; }
    public string LicenceNumber { get; set; } = "";
    public string LicenceCountry { get; set; } = "";
    public DateOnly? LicenceExpiry { get; set; }
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    public string Address { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>租户用过的一本驾照。LicenceKey：规范化的「签发地|号码」（大写，去掉空格横线），全站唯一。</summary>
public class RenterLicence
{
    public Guid Id { get; set; }
    public Guid RenterId { get; set; }
    public string LicenceKey { get; set; } = "";
    public string Country { get; set; } = "";
    public string Number { get; set; } = "";
    public DateOnly? Expiry { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// 租车申请。租户不登录：先拍驾照正反面（建一份 draft，AI 识别后回填表单），再提交租赁意向（new）。
/// 车主看到申请后接受（accepted，建立 / 关联租户）或婉拒（declined）；之后标记已完成（completed）或没来取车（no_show）。
/// </summary>
public class RentalRequest
{
    public Guid Id { get; set; }
    public string CarId { get; set; } = "";
    public Car Car { get; set; } = null!;
    public Guid? RenterId { get; set; }
    public Renter? Renter { get; set; }
    /// <summary>draft、new、accepted、declined、completed、no_show、cancelled（车主取消）、withdrawn（租户自己取消）。</summary>
    public string Status { get; set; } = "draft";
    /// <summary>租户这边的凭据：拍驾照时发给浏览器，提交时带上，证明是同一个人（租户不登录）。</summary>
    public string Secret { get; set; } = "";
    /// <summary>给人看的编号，例如 R-7K3Q9。</summary>
    public string Reference { get; set; } = "";
    public RentalIntent? Intent { get; set; }
    /// <summary>驾照文件（1–4 个：照片或 PDF；正反面可以在一张里，非英文驾照可以带 NZTA 认可的翻译）。</summary>
    public List<string> LicenceFiles { get; set; } = [];
    public LicenceReading? Licence { get; set; }
    /// <summary>AI 没读成时的原因（中英）。</summary>
    public LocalText? LicenceError { get; set; }
    /// <summary>提交时算的检查（驾照有效期、年龄、驾龄、姓名、英文、和照片识别的出入）。</summary>
    public List<RequestCheck> Checks { get; set; } = [];
    public int Days { get; set; }
    public decimal Total { get; set; }
    public string OwnerNote { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? SubmittedAt { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    /// <summary>合同第一次被下载或打印的时间（租户或车主）。之后这次租赁进入车主的「车辆与租户登记簿」。</summary>
    public DateTimeOffset? ContractDownloadedAt { get; set; }
    /// <summary>车主在登记簿里给这一行写的备注（例如租户打印合同后取消的原因）。</summary>
    public string? RegisterNote { get; set; }
}

/// <summary>租户填的租赁意向（和前端 IntentDraft 一致）。日期 yyyy-MM-dd，时间 HH:mm。</summary>
public sealed record RentalIntent(
    string Start, string StartTime, string End, string EndTime, string Pickup, string Return, int Passengers, string Route,
    string HirerName, string HirerAddress, string HirerNzAddress, string HirerPhone, string HirerEmail,
    bool DriverIsHirer, string DriverName, string DriverAddress, string DriverPhone,
    string Dob, string LicenceNo, string LicenceExpiry, string LicenceCountry, string LicenceClass, string LicenceYears,
    bool LicenceNotEnglish, bool HasTranslation, string OtherDrivers, bool SelfDriveOnly, bool Consent);

/// <summary>
/// AI 从驾照正反面读出的内容。日期是 yyyy-MM-dd（AsWritten 是证件上原样的写法，日月顺序有疑问时给车主对照）；读不出为 null。
/// FirstIssued：初次领证日期（中国驾照有；新西兰驾照没有，只有这张卡的签发日 Issued）。
/// </summary>
public sealed record LicenceReading(
    bool IsLicence, string? FullName, string? NativeName, string? Number, string? CardVersion, string? Country, string? State,
    string? Dob, string? Issued, string? FirstIssued, string? Expiry, string? DatesAsWritten, List<string> Classes, string? Conditions,
    bool English, bool BothSides, List<string> Problems, string? Surname = null, string? GivenNames = null,
    bool TranslationIncluded = false, string? TranslationRef = null);

/// <summary>一项检查：level 是 ok / warn / bad；Code 用来区分（licence_expired、age、years、name、english、mismatch_number…）。</summary>
public sealed record RequestCheck(string Code, string Level, LocalText Text);

/// <summary>
/// 一次用车的记录（车主在还车后填，或没来取车时记 no_show，也可以只写备注 note）。按租户汇总出「是否可靠」。
/// Damage：none / minor / major；Payment：ok / late / unpaid；Fines（罚单、过路费）：none / paid / unpaid。
/// </summary>
public class RenterRecord
{
    public Guid Id { get; set; }
    public Guid RenterId { get; set; }
    public Renter Renter { get; set; } = null!;
    public Guid? RequestId { get; set; }
    public string CarId { get; set; } = "";
    public Guid OwnerId { get; set; }
    public User Owner { get; set; } = null!;
    /// <summary>rental、no_show、note。</summary>
    public string Kind { get; set; } = "rental";
    public bool? OnTime { get; set; }
    public string? Damage { get; set; }
    public bool? FuelOk { get; set; }
    public bool? CleanOk { get; set; }
    public string? Payment { get; set; }
    public string? Fines { get; set; }
    /// <summary>1–5 分。</summary>
    public int? Rating { get; set; }
    public string Note { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}
