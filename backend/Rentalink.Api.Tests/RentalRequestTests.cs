using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rentalink.Api.Data;
using Rentalink.Api.DTOs;
using Rentalink.Api.Models;
using Rentalink.Api.Services;

namespace Rentalink.Api.Tests;

/// <summary>租车申请：租户不登录拍驾照、提交意向；车主看申请、接受、开始交接、记用车情况；租户库汇总可靠程度。</summary>
public class RentalRequestTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    // 租户库是所有车主共享的、测试库跨次运行保留：每个测试类实例用一个新的驾照号码
    private readonly string _number = "DL" + Random.Shared.Next(100000, 999999);

    // 租户库也按「姓名 + 生日」认人：每次运行用一个新的名字
    private readonly string _surname = Letters(8);

    /// <summary>随机的字母名字（姓名按字母比较，数字不算）。</summary>
    private static string Letters(int n) => new([.. Enumerable.Range(0, n).Select(_ => (char)('A' + Random.Shared.Next(26)))]);

    /// <summary>每个测试自己的电话和邮箱（租户库也按电话、邮箱提示「可能是同一个人」）。</summary>
    private readonly string _phone = "+64 21 " + Random.Shared.Next(1000000, 9999999);

    private readonly string _email = $"{Guid.NewGuid():N}@example.com";

    private string LicenceReply => LicenceTemplate.Replace("DL123456", _number).Replace("TAO ZHIQI", $"{_surname} ZHIQI");

    private const string LicenceTemplate = """
        {"isLicence":true,"fullName":"TAO ZHIQI","nativeName":"陶志奇","number":"DL123456","cardVersion":"123","country":"New Zealand","state":null,
         "dob":"1990-05-03","issued":"2020-01-10","firstIssued":null,"expiry":"2030-05-03","datesAsWritten":"DOB 03/05/1990; Expiry 03/05/2030",
         "classes":["1"],"conditions":null,"english":true,"bothSides":true,"problems":[]}
        """;

    /// <summary>车主注册、建车，并把车设成能上架（证照齐全），返回车的短名。</summary>
    private async Task<string> ListedCarAsync(HttpClient owner)
    {
        var carId = await TestOwner.CreateCarAsync(owner);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RentalinkDbContext>();
        var car = await db.Cars.Include(c => c.Owner).FirstAsync(c => c.Id == carId);
        car.Owner.TslNumber = "0000001";
        car.Listed = true;
        car.RegoExpiry = car.WofExpiry = DateOnly.FromDateTime(DateTime.Today.AddYears(1));
        car.MinAge = 21;
        car.MinLicenceYears = 1;
        car.MinDays = 2;
        car.DailyRate = 150;
        car.Seats = 7;
        car.Pickups = [new Place("家", "Home", 0)];
        car.Returns = [new Place("家", "Home", 0), new Place("皇后镇", "Queenstown", 300)];
        car.Insurance = new InsuranceInfo { Insurer = "Test", PolicyRef = "P1", CoversHire = true, Expiry = DateOnly.FromDateTime(DateTime.Today.AddYears(1)) };
        await db.SaveChangesAsync();
        return carId;
    }

    private static MultipartFormDataContent LicencePhotos()
    {
        var content = new MultipartFormDataContent();
        content.Add(new ByteArrayContent(File.ReadAllBytes("sample.jpg")), "front", "front.jpg");
        content.Add(new ByteArrayContent(File.ReadAllBytes("sample.jpg")), "back", "back.jpg");
        return content;
    }

    private RentalIntent Intent(string returnPlace = "Queenstown", string? licenceNo = null, string? name = null) => new(
        "2027-01-10", "10:00", "2027-01-15", "10:00", "Home", returnPlace, 3, "Christchurch → Tekapo → Queenstown",
        name ?? $"Zhiqi {_surname}", "1 Test St, Shanghai, China", "", _phone, _email,
        true, "", "", "", "1990-05-03", licenceNo ?? $"{_number[..2]} {_number[2..5]}-{_number[5..]}", "2030-05-03", "New Zealand", "1", "5", false, false, "", true, true);

    [Fact]
    public async Task Renter_sends_licence_and_intent_and_owner_accepts_and_records_the_rental()
    {
        var owner = factory.CreateClient();
        var carId = await ListedCarAsync(owner);
        factory.Model.Replies["submit_licence"] = LicenceReply;

        // 租户不登录
        var renter = factory.CreateClient();
        var upload = await renter.PostAsync($"/api/cars/{carId}/requests/licence", LicencePhotos());
        upload.EnsureSuccessStatusCode();
        var licence = (await upload.Content.ReadFromJsonAsync<LicenceUploadDto>())!;
        Assert.Equal(_number, licence.Licence!.Number);
        Assert.Equal("1990-05-03", licence.Licence.Dob);

        // 拿错 secret 提交不了
        var wrong = await renter.PostAsJsonAsync($"/api/cars/{carId}/requests/{licence.Id}/submit", new SubmitRequestDto { Secret = "nope", Intent = Intent() });
        Assert.Equal(HttpStatusCode.NotFound, wrong.StatusCode);

        var submit = await renter.PostAsJsonAsync($"/api/cars/{carId}/requests/{licence.Id}/submit", new SubmitRequestDto { Secret = licence.Secret, Intent = Intent() });
        submit.EnsureSuccessStatusCode();
        var sent = (await submit.Content.ReadFromJsonAsync<RequestSubmittedDto>())!;
        Assert.StartsWith("R-", sent.Reference);
        Assert.DoesNotContain(sent.Checks, c => c.Code.StartsWith("mismatch")); // 号码空格横线、姓名顺序不同都算对上

        // 租户看不到车主接口，也打不开驾照照片
        Assert.Equal(HttpStatusCode.Unauthorized, (await renter.GetAsync("/api/owner/requests")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await renter.GetAsync($"/api/owner/requests/{sent.Id}/licence/0")).StatusCode);

        var list = (await owner.GetFromJsonAsync<List<RentalRequestSummaryDto>>("/api/owner/requests"))!;
        var row = Assert.Single(list);
        Assert.Equal(("new", 5, 1050m), (row.Status, row.Days, row.Total)); // 5 天 × 150 + 异地还车 300
        Assert.Null(row.RenterLevel);

        var detail = (await owner.GetFromJsonAsync<RentalRequestDto>($"/api/owner/requests/{sent.Id}"))!;
        Assert.Equal($"{_surname} ZHIQI", detail.Licence!.FullName);
        Assert.Equal(2, detail.LicenceFiles.Count);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync(detail.LicenceFiles[0].Url)).StatusCode);
        Assert.Null(detail.Renter);

        var accept = await owner.PutAsJsonAsync($"/api/owner/requests/{sent.Id}/status", new UpdateRequestStatusDto { Status = "accepted" });
        accept.EnsureSuccessStatusCode();
        var accepted = (await accept.Content.ReadFromJsonAsync<RentalRequestDto>())!;
        Assert.True(accepted.RenterLinked);
        Assert.Equal("none", accepted.Renter!.Level);

        var handover = (await (await owner.PostAsync($"/api/owner/requests/{sent.Id}/handover", null)).Content.ReadFromJsonAsync<RentalRequestDto>())!;
        Assert.NotNull(handover.HandoverId);

        var record = await owner.PostAsJsonAsync($"/api/owner/renters/{accepted.Renter.Id}/records", new NewRenterRecordDto
        {
            Kind = "rental", CarId = carId, RequestId = sent.Id, OnTime = false, Damage = "none", FuelOk = true, CleanOk = true, Payment = "ok", Fines = "none", Rating = 4
        });
        record.EnsureSuccessStatusCode();
        var renterDto = (await record.Content.ReadFromJsonAsync<RenterDto>())!;
        Assert.Equal("warn", renterDto.Summary.Level); // 晚还一次
        Assert.Contains(renterDto.Summary.Reasons, r => r.Contains("晚还车") || r.Contains("Late"));

        var done = (await owner.GetFromJsonAsync<RentalRequestDto>($"/api/owner/requests/{sent.Id}"))!;
        Assert.Equal("completed", done.Summary.Status);
        Assert.True(done.Recorded);

        // 同一个人（同一张驾照）再来申请：车主一眼看到以前的记录
        factory.Model.Replies["submit_licence"] = LicenceReply;
        var again = (await (await renter.PostAsync($"/api/cars/{carId}/requests/licence", LicencePhotos())).Content.ReadFromJsonAsync<LicenceUploadDto>())!;
        (await renter.PostAsJsonAsync($"/api/cars/{carId}/requests/{again.Id}/submit", new SubmitRequestDto { Secret = again.Secret, Intent = Intent("Home", _number.ToLowerInvariant()) }))
            .EnsureSuccessStatusCode();
        var second = (await owner.GetFromJsonAsync<List<RentalRequestSummaryDto>>("/api/owner/requests"))!.First(r => r.Status == "new");
        Assert.Equal("warn", second.RenterLevel);
    }

    [Fact]
    public async Task Downloaded_contracts_stay_in_the_register_of_vehicles_and_hirers()
    {
        var owner = factory.CreateClient();
        var carId = await ListedCarAsync(owner);
        factory.Model.Replies["submit_licence"] = LicenceReply;
        var renter = factory.CreateClient();

        async Task<LicenceUploadDto> SubmitAsync()
        {
            var licence = (await (await renter.PostAsync($"/api/cars/{carId}/requests/licence", LicencePhotos())).Content.ReadFromJsonAsync<LicenceUploadDto>())!;
            (await renter.PostAsJsonAsync($"/api/cars/{carId}/requests/{licence.Id}/submit", new SubmitRequestDto { Secret = licence.Secret, Intent = Intent() })).EnsureSuccessStatusCode();
            return licence;
        }

        HttpRequestMessage Downloaded(LicenceUploadDto licence, string secret, string action = "contract-downloaded")
        {
            var message = new HttpRequestMessage(HttpMethod.Post, $"/api/cars/{carId}/requests/{licence.Id}/{action}");
            message.Headers.Add("X-Request-Secret", secret);
            return message;
        }

        var kept = await SubmitAsync();
        var notDownloaded = await SubmitAsync();
        var withdrawn = await SubmitAsync();
        var byOwner = await SubmitAsync();

        // 提交了但还没下载合同：登记簿里没有
        Assert.Empty((await owner.GetFromJsonAsync<HireRegisterDto>("/api/owner/register"))!.Rows);

        Assert.Equal(HttpStatusCode.NotFound, (await renter.SendAsync(Downloaded(kept, "nope"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await renter.SendAsync(Downloaded(kept, kept.Secret))).StatusCode);
        (await renter.SendAsync(Downloaded(withdrawn, withdrawn.Secret))).EnsureSuccessStatusCode();
        (await renter.SendAsync(Downloaded(withdrawn, withdrawn.Secret, "cancel"))).EnsureSuccessStatusCode();
        (await owner.PostAsync($"/api/owner/requests/{byOwner.Id}/contract-downloaded", null)).EnsureSuccessStatusCode();

        var register = (await owner.GetFromJsonAsync<HireRegisterDto>("/api/owner/register"))!;
        // 租户下载的、车主下载的、下载后租户取消的都在（登记簿记录租户意愿，录入后不删）；没下载过的不在
        Assert.Equal(3, register.Rows.Count);
        Assert.DoesNotContain(register.Rows, r => r.RequestId == notDownloaded.Id);
        Assert.Equal("withdrawn", register.Rows.Single(r => r.RequestId == withdrawn.Id).Status);

        // 车主给取消的那一行写备注；没进登记簿的不能写
        var noted = await owner.PutAsJsonAsync($"/api/owner/register/{withdrawn.Id}/note", new RegisterNoteDto { Note = "  Hirer cancelled by phone  " });
        noted.EnsureSuccessStatusCode();
        Assert.Equal("Hirer cancelled by phone", (await noted.Content.ReadFromJsonAsync<HireRegisterRowDto>())!.Note);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PutAsJsonAsync($"/api/owner/register/{notDownloaded.Id}/note", new RegisterNoteDto { Note = "x" })).StatusCode);
        var row = register.Rows.Single(r => r.RequestId == kept.Id);
        var intent = Intent();
        Assert.Equal((intent.Start, intent.StartTime, intent.HirerName, intent.HirerAddress), (row.StartDate, row.StartTime, row.HirerName, row.HirerAddress));
        Assert.Equal((intent.End, intent.EndTime, false), (row.ReturnDate, row.ReturnTime, row.Returned));
        Assert.StartsWith("R-", row.Reference);

        // 别的车主看不到
        var other = factory.CreateClient();
        await ListedCarAsync(other);
        Assert.Empty((await other.GetFromJsonAsync<HireRegisterDto>("/api/owner/register"))!.Rows);
    }

    [Fact]
    public async Task Renter_can_cancel_a_draft_or_a_sent_request()
    {
        var owner = factory.CreateClient();
        var carId = await ListedCarAsync(owner);
        factory.Model.Replies["submit_licence"] = LicenceReply;
        var renter = factory.CreateClient();

        HttpRequestMessage Cancel(Guid id, string secret)
        {
            var message = new HttpRequestMessage(HttpMethod.Post, $"/api/cars/{carId}/requests/{id}/cancel");
            message.Headers.Add("X-Request-Secret", secret);
            return message;
        }

        // 只拍了驾照、还没提交：取消就连照片一起删掉
        var draft = (await (await renter.PostAsync($"/api/cars/{carId}/requests/licence", LicencePhotos())).Content.ReadFromJsonAsync<LicenceUploadDto>())!;
        Assert.Equal(HttpStatusCode.NotFound, (await renter.SendAsync(Cancel(draft.Id, "nope"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await renter.SendAsync(Cancel(draft.Id, draft.Secret))).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            Assert.False(await scope.ServiceProvider.GetRequiredService<RentalinkDbContext>().RentalRequests.AnyAsync(r => r.Id == draft.Id));
        }

        // 提交以后取消：车主看到「租户已取消」，不能再取消第二次
        var licence = (await (await renter.PostAsync($"/api/cars/{carId}/requests/licence", LicencePhotos())).Content.ReadFromJsonAsync<LicenceUploadDto>())!;
        (await renter.PostAsJsonAsync($"/api/cars/{carId}/requests/{licence.Id}/submit", new SubmitRequestDto { Secret = licence.Secret, Intent = Intent() })).EnsureSuccessStatusCode();
        var cancelled = await renter.SendAsync(Cancel(licence.Id, licence.Secret));
        cancelled.EnsureSuccessStatusCode();
        Assert.Equal("withdrawn", (await cancelled.Content.ReadFromJsonAsync<RenterRequestViewDto>())!.Status);
        var row = Assert.Single((await owner.GetFromJsonAsync<List<RentalRequestSummaryDto>>("/api/owner/requests"))!);
        Assert.Equal(("withdrawn", "租户已取消"), (row.Status, row.StatusText));
        Assert.Equal(HttpStatusCode.Conflict, (await renter.SendAsync(Cancel(licence.Id, licence.Secret))).StatusCode);
    }

    [Fact]
    public async Task Differences_from_the_licence_photo_are_flagged_for_the_owner()
    {
        var owner = factory.CreateClient();
        var carId = await ListedCarAsync(owner);
        factory.Model.Replies["submit_licence"] = LicenceReply.Replace("\"english\":true", "\"english\":false").Replace("\"problems\":[]", "\"problems\":[\"glare\"]");
        var renter = factory.CreateClient();
        var licence = (await (await renter.PostAsync($"/api/cars/{carId}/requests/licence", LicencePhotos())).Content.ReadFromJsonAsync<LicenceUploadDto>())!;
        Assert.Single(licence.Problems);

        var submit = await renter.PostAsJsonAsync($"/api/cars/{carId}/requests/{licence.Id}/submit",
            new SubmitRequestDto { Secret = licence.Secret, Intent = Intent(licenceNo: "DL999999", name: "Someone Else") });
        submit.EnsureSuccessStatusCode();
        var codes = (await submit.Content.ReadFromJsonAsync<RequestSubmittedDto>())!.Checks.Select(c => c.Code).ToList();
        Assert.Contains("mismatch_number", codes);
        Assert.Contains("mismatch_name", codes);
        Assert.Contains("english_photo", codes);
        Assert.Contains("photo_glare", codes);

        // 提交过的不能再提交
        var again = await renter.PostAsJsonAsync($"/api/cars/{carId}/requests/{licence.Id}/submit", new SubmitRequestDto { Secret = licence.Secret, Intent = Intent() });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task Rules_that_fail_block_the_request_and_unlisted_cars_take_none()
    {
        var owner = factory.CreateClient();
        var carId = await ListedCarAsync(owner);
        factory.Model.Replies["submit_licence"] = LicenceReply;
        var renter = factory.CreateClient();
        var licence = (await (await renter.PostAsync($"/api/cars/{carId}/requests/licence", LicencePhotos())).Content.ReadFromJsonAsync<LicenceUploadDto>())!;
        var tooYoung = Intent() with { Dob = "2010-01-01" };
        var submit = await renter.PostAsJsonAsync($"/api/cars/{carId}/requests/{licence.Id}/submit", new SubmitRequestDto { Secret = licence.Secret, Intent = tooYoung });
        Assert.Equal(HttpStatusCode.BadRequest, submit.StatusCode);
        // 持照年数选填：不填也能提交到检查这一步（这里因为年龄不够被拦）
        Assert.DoesNotContain("licenceYears", RequestRules.Missing(Intent() with { LicenceYears = "" }));
        var noConsent = Intent() with { Consent = false };
        submit = await renter.PostAsJsonAsync($"/api/cars/{carId}/requests/{licence.Id}/submit", new SubmitRequestDto { Secret = licence.Secret, Intent = noConsent });
        Assert.Equal(HttpStatusCode.BadRequest, submit.StatusCode);

        var hidden = await TestOwner.CreateCarAsync(factory.CreateClient());
        Assert.Equal(HttpStatusCode.NotFound, (await renter.PostAsync($"/api/cars/{hidden}/requests/licence", LicencePhotos())).StatusCode);
    }

    /// <summary>同一个人换一本驾照（新西兰 → 中国）来租：按姓名 + 出生日期认出来，以前的记录跟着走；接受后两本驾照都在这个人名下。</summary>
    [Fact]
    public async Task Same_person_with_another_licence_is_matched_by_name_and_birthday()
    {
        var owner = factory.CreateClient();
        var carId = await ListedCarAsync(owner);
        var renter = factory.CreateClient();
        var name = Letters(10); // 每次运行一个新的人（测试库跨次运行保留）
        var digits = Random.Shared.Next(100000, 999999).ToString();
        var dob = $"19{Random.Shared.Next(50, 99)}-0{Random.Shared.Next(1, 9)}-1{Random.Shared.Next(0, 9)}";

        async Task<RequestSubmittedDto> Apply(string country, string number, string licenceName, string phone, string? birthday = null, string? email = null)
        {
            factory.Model.Replies["submit_licence"] = LicenceTemplate.Replace("DL123456", number).Replace("TAO ZHIQI", licenceName)
                .Replace("New Zealand", country).Replace("1990-05-03", birthday ?? dob);
            var up = (await (await renter.PostAsync($"/api/cars/{carId}/requests/licence", LicencePhotos())).Content.ReadFromJsonAsync<LicenceUploadDto>())!;
            var intent = Intent(licenceNo: number, name: $"Ann {name}") with { LicenceCountry = country, Dob = birthday ?? dob, HirerPhone = phone, HirerEmail = email ?? _email };
            var res = await renter.PostAsJsonAsync($"/api/cars/{carId}/requests/{up.Id}/submit", new SubmitRequestDto { Secret = up.Secret, Intent = intent });
            res.EnsureSuccessStatusCode();
            return (await res.Content.ReadFromJsonAsync<RequestSubmittedDto>())!;
        }

        // 第一次：新西兰驾照，接受，记一次严重损坏
        var first = await Apply("New Zealand", "NZ" + digits, $"{name} ANN", "021 555 " + digits);
        var accepted = (await (await owner.PutAsJsonAsync($"/api/owner/requests/{first.Id}/status", new UpdateRequestStatusDto { Status = "accepted" })).Content.ReadFromJsonAsync<RentalRequestDto>())!;
        (await owner.PostAsJsonAsync($"/api/owner/renters/{accepted.Renter!.Id}/records", new NewRenterRecordDto
        {
            Kind = "rental", CarId = carId, RequestId = first.Id, OnTime = true, Damage = "major", FuelOk = true, CleanOk = true, Payment = "ok", Fines = "none", Rating = 2
        })).EnsureSuccessStatusCode();

        // 第二次：换成中国驾照（号码不同），姓名顺序也不同 → 还是同一个人，严重问题跟着走
        var secondPhone = "+64 99 " + Random.Shared.Next(1000000, 9999999);
        var second = await Apply("China", "CN" + digits + "0000", $"ANN {name}", secondPhone);
        var detail = (await owner.GetFromJsonAsync<RentalRequestDto>($"/api/owner/requests/{second.Id}"))!;
        Assert.Equal("name_dob", detail.RenterMatch);
        Assert.Equal(accepted.Renter.Id, detail.Renter!.Id);
        Assert.Equal("bad", detail.Renter.Level);
        Assert.NotNull(detail.RenterMatchNote);

        (await owner.PutAsJsonAsync($"/api/owner/requests/{second.Id}/status", new UpdateRequestStatusDto { Status = "accepted" })).EnsureSuccessStatusCode();
        var person = (await owner.GetFromJsonAsync<RenterDto>($"/api/owner/renters/{accepted.Renter.Id}"))!;
        Assert.Equal(2, person.Licences.Count);

        // 第三次：生日不同、驾照和邮箱也不同，但电话和这个人一样（区号写法不同）→ 不合并，只提醒「可能是同一个人」
        var third = await Apply("Australia", "AU" + digits, $"{name} ANN", "0" + secondPhone[4..], birthday: "1970-01-01", email: $"{Guid.NewGuid():N}@example.com");
        var hinted = (await owner.GetFromJsonAsync<RentalRequestDto>($"/api/owner/requests/{third.Id}"))!;
        Assert.Null(hinted.Renter);
        var hint = Assert.Single(hinted.PossibleRenters);
        Assert.Equal((accepted.Renter.Id, "phone"), (hint.Renter.Id, hint.Why));
    }

    [Fact]
    public void Reliability_turns_bad_on_serious_problems()
    {
        RenterRecord R(string kind = "rental", string? damage = "none", string? payment = "ok", int? rating = 5) =>
            new() { Kind = kind, Damage = damage, Payment = payment, Rating = rating, OnTime = true, FuelOk = true, CleanOk = true, Fines = "none" };
        Assert.Equal("none", RequestRules.Reliability([]).Level);
        Assert.Equal("ok", RequestRules.Reliability([R(), R()]).Level);
        Assert.Equal("warn", RequestRules.Reliability([R(damage: "minor")]).Level);
        Assert.Equal("bad", RequestRules.Reliability([R(), R(kind: "no_show", damage: null, payment: null, rating: null)]).Level);
        Assert.Equal("bad", RequestRules.Reliability([R(payment: "unpaid")]).Level);
        Assert.Equal("bad", RequestRules.Reliability([R(rating: 2)]).Level);
    }

    [Theory]
    [InlineData("TAO ZHIQI", "Zhiqi Tao", true)]
    [InlineData("TAO ZHI QI", "Zhiqi Tao", true)]
    [InlineData("SMITH John Michael", "John Smith", true)]
    [InlineData("SMITH John", "Jane Smith", false)]
    public void Names_match_regardless_of_order_and_spacing(string licence, string form, bool same) =>
        Assert.Equal(same, RequestRules.SameName(licence, form));

    [Fact]
    public void Licence_key_ignores_spacing_and_country_spelling() =>
        Assert.Equal(RequestRules.LicenceKey("NZ", "dl 123-456"), RequestRules.LicenceKey("New Zealand", "DL123456"));
}
