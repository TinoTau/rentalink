using System.ComponentModel.DataAnnotations;
using Rentalink.Api.Models;

namespace Rentalink.Api.DTOs;

// ---------- 账户 ----------

public sealed class RegisterDto
{
    [Required] public string Username { get; set; } = "";
    [Required] public string Password { get; set; } = "";
    [Required] public string Name { get; set; } = "";
    /// <summary>配置了 Auth:InviteCode 时必须填对（只给自己和朋友注册）。</summary>
    public string? InviteCode { get; set; }
}

public sealed class LoginDto
{
    [Required] public string Username { get; set; } = "";
    [Required] public string Password { get; set; } = "";
}

/// <summary>车主改密码：要输入现在的密码。</summary>
public sealed class ChangePasswordDto
{
    [Required] public string Current { get; set; } = "";
    [Required] public string Password { get; set; } = "";
}

/// <summary>车主资料，合同第 1 节用。TSL 编号和到期日只能通过拍 TSL 证书更新。</summary>
public sealed class ProfileDto
{
    [Required] public string Name { get; set; } = "";
    public string FullName { get; set; } = "";
    public string TradingName { get; set; } = "";
    public string Address { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
}

public sealed record SessionUserDto(
    Guid Id,
    string Username,
    string Name,
    string FullName,
    string TradingName,
    string Address,
    string Phone,
    string Email,
    string TslNumber,
    DateOnly? TslExpiry);

// ---------- 车辆（租户看到的） ----------

public sealed record OwnerDto(string Name, string FullName, string TradingName, string Tsl, string Address, string Phone, string Email);

public sealed record PlaceDto(string Zh, string En, decimal Fee);

public sealed record TextPairDto(string Zh, string En);

public sealed record PolicyPagesDto(int Use, int Excess, int Drivers, int Exclusions);

public sealed record InsuranceDto(
    string Insurer,
    string PolicyRef,
    string CoverType,
    bool CoversHire,
    string Cover,
    decimal Excess,
    string? ExtraExcess,
    string? ExtraExcessEn,
    string Drivers,
    List<string> Exclusions,
    DateOnly? Expiry,
    /// <summary>保单原文 PDF；车主上传的是照片时为 null。</summary>
    string? Pdf,
    PolicyPagesDto Pages);

public sealed record CarPhotoDto(
    Guid Id,
    string Stage,
    string Angle,
    string Label,
    string Src,
    string Verdict,
    string? Reason,
    Dictionary<string, string?> Readings,
    DateTimeOffset CreatedAt);

/// <summary>漫游的一个机位。Depth 是深度图地址（没有时按固定距离显示）；Position 是在车里的位置 [x 右, y 下, z 前]。</summary>
/// <summary>PersonYaw：拍摄者原来在的方向（度，车头 0、右为正）。车主检查去人效果用。</summary>
public sealed record TourNodeDto(string Id, string Label, string Src, string? Depth, double[] Position, bool LowLight, double? PersonYaw);

/// <summary>车内漫游的提醒。NodeId：和哪个机位有关（车主点「查看」直接走过去、转到 Yaw 方向）；Action：check（请看一眼）或 reshoot（需要补拍）。</summary>
public sealed record TourWarningDto(string Text, string Action, string? NodeId, double? Yaw);

public sealed record CarDto(
    string Id,
    string Name,
    string Make,
    string Model,
    int? Year,
    string Plate,
    string Type,
    int Seats,
    int Bags,
    string Fuel,
    string Transmission,
    string Drive,
    string Color,
    string ColorName,
    decimal DailyRate,
    int MinDays,
    int MinAge,
    int MinLicenceYears,
    TextPairDto KmIncluded,
    decimal ExtraKmRate,
    string FuelRule,
    decimal Bond,
    int FreeCancelDays,
    List<PlaceDto> Pickups,
    List<PlaceDto> Returns,
    List<string> Rules,
    bool SnowChains,
    string Roadside,
    InsuranceDto? Insurance,
    /// <summary>车主登记时按引导拍的外观照片（不含仪表盘），按角度顺序。</summary>
    List<CarPhotoDto> Photos,
    /// <summary>车内漫游的机位，从车头到车尾，第一个是打开时站的位置。为空表示还没有生成。</summary>
    List<TourNodeDto> Tour,
    int TourVersion,
    /// <summary>车外 360，还没有为 null。</summary>
    SpinDto? Spin,
    OwnerDto Owner,
    /// <summary>车辆证照（租户页「车辆证照」）：都是车主拍照、AI 识别、车主确认过的；任何一项过期或缺失，车就不会出现在租户列表里。</summary>
    CarPapersDto Papers);

/// <summary>Rego、WOF / COF 到期日（FitnessType：WOF 或 COF，没读到为 null），里程和读数日期（仪表盘照片），车主 TSL 到期日。保单到期日在 Insurance.Expiry。</summary>
public sealed record CarPapersDto(DateOnly? RegoExpiry, DateOnly? WofExpiry, int? OdometerKm, DateOnly? OdometerReadOn, DateOnly? TslExpiry, string? FitnessType);

// ---------- 车主：车辆管理 ----------

/// <summary>车主可以直接改的车辆信息。车牌、到期日、里程、保单等只能通过拍照识别 + 确认更新。</summary>
public sealed class CarInputDto
{
    [Required] public string Name { get; set; } = "";
    public string Type { get; set; } = "SUV";
    public int Seats { get; set; } = 5;
    public int Bags { get; set; } = 2;
    public string Fuel { get; set; } = "";
    public string Transmission { get; set; } = "自动";
    public string Drive { get; set; } = "";
    public string Color { get; set; } = "#8c8c8c";
    public int? Year { get; set; }
    public decimal DailyRate { get; set; }
    public int MinDays { get; set; } = 1;
    public int MinAge { get; set; } = 21;
    public int MinLicenceYears { get; set; } = 1;
    public string KmIncludedZh { get; set; } = "不限";
    public string KmIncludedEn { get; set; } = "Unlimited";
    public decimal ExtraKmRate { get; set; }
    public string FuelRule { get; set; } = "";
    public decimal Bond { get; set; }
    public int FreeCancelDays { get; set; }
    public List<PlaceDto> Pickups { get; set; } = [];
    public List<PlaceDto> Returns { get; set; } = [];
    public List<string> Rules { get; set; } = [];
    /// <summary>车主规则、油费规则的英文。空着且配置了 AI 时，保存时自动翻译。</summary>
    public List<string> RulesEn { get; set; } = [];
    public string FuelRuleEn { get; set; } = "";
    public bool SnowChains { get; set; }
    public string Roadside { get; set; } = "";
    public bool Listed { get; set; }
}

public sealed class NewCarDto
{
    /// <summary>网址里用的短名：小写字母、数字、连字符，例如 vellfire。</summary>
    [Required] public string Id { get; set; } = "";
    [Required] public string Name { get; set; } = "";
}

public sealed record ComplianceItemDto(string Key, string Label, string State, DateOnly? Expiry, string Detail);

/// <summary>Needed：必填（这份资料就是为了这一项）。</summary>
public sealed record DocumentFieldDto(string Key, string Label, string Type, bool Needed);

public sealed record DocumentKindDto(
    string Key,
    string Label,
    string Scope,
    bool Required,
    bool AcceptsPdf,
    string ShootingTip,
    List<DocumentFieldDto> Fields);

public sealed record DocumentDto(
    Guid Id,
    string Kind,
    /// <summary>recognized（AI 已读，待确认）、manual（没有 AI，请手动填写）、confirmed（已确认）。</summary>
    string Status,
    Dictionary<string, string?> Fields,
    string? Error,
    string FileUrl,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ConfirmedAt);

public sealed class ConfirmDocumentDto
{
    public Dictionary<string, string?> Fields { get; set; } = [];
}

public sealed record PhotoAngleDto(string Key, string Label, string Tip);

public sealed record OwnerCarDto(
    CarDto Car,
    CarInputDto Input,
    bool Listed,
    /// <summary>上架且资料都有效，租户能看到。</summary>
    bool Visible,
    List<ComplianceItemDto> Compliance,
    /// <summary>每种资料最新的一次（没拍过的不在里面）。</summary>
    List<DocumentDto> Documents,
    /// <summary>登记照片每个角度最新的一张，含仪表盘。</summary>
    List<CarPhotoDto> ListingPhotos);

/// <summary>车主「我的车」列表的一行：Cover 是列表缩略图（正前方外观照，没有就取第一张），Photos 是外观照片张数，TourSpots 是车内全景的机位数。</summary>
public sealed record OwnerCarSummaryDto(string Id, string Name, string Plate, bool Listed, bool Visible, List<ComplianceItemDto> Compliance, string? Cover, int Photos, int TourSpots);

/// <summary>登记页需要的固定定义：资料种类、拍照角度、AI 是否可用。</summary>
public sealed record RegistrationGuideDto(List<DocumentKindDto> Documents, List<PhotoAngleDto> Angles, bool AiEnabled);

// ---------- 交接 ----------

public sealed class NewHandoverDto
{
    [Required] public string RenterName { get; set; } = "";
}

public sealed record HandoverDto(
    Guid Id,
    string CarId,
    string CarName,
    string Plate,
    /// <summary>车型（SUV、MPV、小型车），引导拍照按它画取景轮廓。</summary>
    string CarType,
    string RenterName,
    DateTimeOffset CreatedAt,
    List<CarPhotoDto> Pickup,
    List<CarPhotoDto> Return,
    List<PhotoAngleDto> Angles,
    bool AiEnabled);

// ---------- 车内全景 ----------

public sealed record TourProblemDto(string Code, string Message);

public sealed record TourCaptureDto(
    Guid Id,
    string FileName,
    string Status,
    string? Stage,
    string? Verdict,
    /// <summary>位置（前排、第二排……）：AI 认的，车主可以改；没处理完或认不出为 null。ZoneKey 是对应的代码。</summary>
    string? Zone,
    string? ZoneKey,
    List<TourProblemDto> Problems,
    DateTimeOffset? CapturedAt,
    string? Error,
    DateTimeOffset CreatedAt);

/// <summary>Busy：还有拍摄在排队或处理；Building：正在生成漫游。</summary>
/// <summary>
/// 车外 360：Frames 张等角度的画面，第 i 张是 /api/cars/{id}/spin/{size}/{i}?v={Version}（size：full 长边 1280，small 长边 640）。
/// DragLeftNext：往左拖是下一张。
/// </summary>
public sealed record SpinDto(int Version, int Frames, int Width, int Height, bool DragLeftNext);

/// <summary>车主的车外 360 页面：现在的成品、是否正在处理、提示（已翻译）、上次失败原因、拍摄要求、上传限制。</summary>
public sealed record SpinStateDto(SpinDto? Spin, bool Building, List<string> Warnings, string? Error, List<string> Guide, int MinFrames, int MaxFrames);

public sealed record TourStateDto(
    List<TourCaptureDto> Captures,
    List<string> Guide,
    List<TourNodeDto> Nodes,
    int Version,
    List<TourWarningDto> Warnings,
    bool Busy,
    bool Building,
    string? Error,
    bool AiEnabled,
    /// <summary>车主改位置时的选项（前排、第二排、第三排）。</summary>
    List<OptionDto> Zones);

public sealed record OptionDto(string Key, string Label);

/// <summary>交接时确认的油量：E 到 F 之间第几格（0–8）。</summary>
public sealed record FuelDto(int Eighths);

/// <summary>车主改某一段拍摄的位置（AI 认错时）。改完重新生成漫游。</summary>
public sealed record TourZoneDto(string Zone);

public sealed record RecognitionStatusDto(bool Enabled, string Model);

// ---------- 租车申请、租户 ----------

/// <summary>拍驾照后的结果：Id + Secret 提交意向时带上（租户不登录）；Licence 是 AI 读出的内容（AI 没开或没读成为 null，Error 说明原因）。</summary>
public sealed record LicenceUploadDto(Guid Id, string Secret, LicenceReading? Licence, List<string> Problems, string? Error);

/// <summary>租户提交意向。</summary>
public sealed class SubmitRequestDto
{
    [Required] public string Secret { get; set; } = "";
    [Required] public RentalIntent Intent { get; set; } = null!;
}

public sealed record RequestCheckDto(string Code, string Level, string Text);

public sealed record LicenceFileDto(string Url, bool Pdf);

/// <summary>租户自己看提交过的申请（重新打开合同）。Translation：附了 NZTA 认可翻译时是翻译编号（读不出为空字符串），没附为 null。
/// LongTerm：照片上的驾照读得出、但没有到期日（例如中国驾照「长期」）。</summary>
public sealed record RenterRequestViewDto(Guid Id, string Reference, string Status, string StatusText, RentalIntent Intent, string? Translation, bool LongTerm);

/// <summary>提交结果：编号（租户联系车主时报这个）和检查清单。</summary>
public sealed record RequestSubmittedDto(Guid Id, string Reference, List<RequestCheckDto> Checks);

/// <summary>车主的申请列表的一行。Worst：检查里最差的一项（ok / warn / bad）；RenterLevel：对上的租户的可靠程度（没对上为 null）。</summary>
public sealed record RentalRequestSummaryDto(
    Guid Id, string Reference, string CarId, string CarName, string Status, string StatusText,
    string HirerName, string Start, string End, int Days, decimal Total, DateTimeOffset? SubmittedAt, string Worst, string? RenterLevel);

/// <summary>车主看的申请详情。驾照照片地址只有车主能打开。</summary>
public sealed record RentalRequestDto(
    RentalRequestSummaryDto Summary,
    RentalIntent Intent,
    LicenceReading? Licence,
    string? LicenceError,
    List<string> LicenceProblems,
    /// <summary>驾照文件（照片或 PDF）的地址，只有车主能打开。</summary>
    List<LicenceFileDto> LicenceFiles,
    List<RequestCheckDto> Checks,
    string OwnerNote,
    /// <summary>已关联的租户；还没接受时按驾照号码在租户库里找到的同一个人；都没有为 null。</summary>
    RenterSummaryDto? Renter,
    bool RenterLinked,
    Guid? HandoverId,
    /// <summary>这份申请已经填过用车记录。</summary>
    bool Recorded,
    /// <summary>怎么对上 Renter 的：licence（同一本驾照）或 name_dob（换了驾照，姓名和出生日期一样）；没对上为 null。</summary>
    string? RenterMatch,
    string? RenterMatchNote,
    /// <summary>电话或邮箱和库里某人一样、但姓名或生日不同：可能是同一个人，请车主核对。</summary>
    List<RenterHintDto> PossibleRenters);

/// <summary>Why：phone 或 email；Text：给车主看的说明。</summary>
public sealed record RenterHintDto(RenterSummaryDto Renter, string Why, string Text);

/// <summary>
/// 车辆与租户登记簿（Register of Vehicles and Hirers，Operator Licensing Rule 2017 第 4.1 条）的一行：一次租赁一行。
/// ReturnDate / ReturnTime：已还车按还车拍照的时间，还没还按申请里的计划（Returned = false）。日期 yyyy-MM-dd，时间 HH:mm（新西兰时间）。
/// </summary>
public sealed record HireRegisterRowDto(
    Guid RequestId, string Reference, string Status, string StatusText, string Make, string Model, string Plate,
    string StartDate, string StartTime, string HirerName, string HirerAddress, string ReturnDate, string ReturnTime, bool Returned, string? Note);

/// <summary>车主的登记簿：表头的经营者名称和 TSL 编号，加上每次租赁一行（按取车时间排序）。</summary>
public sealed record HireRegisterDto(string OperatorName, string TslNumber, List<HireRegisterRowDto> Rows);

/// <summary>登记簿一行的车主备注；空白表示删掉备注。</summary>
public sealed class RegisterNoteDto
{
    [MaxLength(40)] public string? Note { get; set; }
}

public sealed class UpdateRequestStatusDto
{
    [Required] public string Status { get; set; } = "";
    public string? Note { get; set; }
}

/// <summary>租户库的一行。Level：ok / warn / bad / none（见 RequestRules.Reliability）。</summary>
public sealed record RenterSummaryDto(
    Guid Id, string FullName, string LicenceCountry, string LicenceNumber, string Level, string LevelText, List<string> Reasons,
    int Rentals, DateTimeOffset? LastRecordAt);

public sealed record RenterRequestDto(Guid Id, string Reference, string CarName, string Start, string End, string Status, string StatusText, bool Mine);

public sealed record RenterRecordDto(
    Guid Id, string Kind, string CarId, string CarName, string OwnerName, bool Mine, string? RequestReference,
    bool? OnTime, string? Damage, bool? FuelOk, bool? CleanOk, string? Payment, string? Fines, int? Rating, string Note, DateTimeOffset CreatedAt);

public sealed record RenterLicenceDto(string Country, string Number, string? Expiry);

public sealed record RenterDto(
    RenterSummaryDto Summary, string? Dob, string? LicenceExpiry, string Phone, string Email, string Address, List<RenterLicenceDto> Licences,
    List<RenterRequestDto> Requests, List<RenterRecordDto> Records);

/// <summary>车主填的一次用车记录。CarId 必须是自己的车；RequestId 可选（从申请页填时带上）。</summary>
public sealed class NewRenterRecordDto
{
    [Required] public string Kind { get; set; } = "rental";
    [Required] public string CarId { get; set; } = "";
    public Guid? RequestId { get; set; }
    public bool? OnTime { get; set; }
    public string? Damage { get; set; }
    public bool? FuelOk { get; set; }
    public bool? CleanOk { get; set; }
    public string? Payment { get; set; }
    public string? Fines { get; set; }
    [Range(1, 5)] public int? Rating { get; set; }
    [StringLength(1000)] public string Note { get; set; } = "";
}
