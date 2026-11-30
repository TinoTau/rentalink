using System.Net;
using System.Net.Http.Json;
using Rentalink.Api.DTOs;

namespace Rentalink.Api.Tests;

public class RegistrationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly string Photo = Path.Combine(AppContext.BaseDirectory, "sample.jpg");
    private static readonly string Pdf = Path.Combine(AppContext.BaseDirectory, "sample-policy.pdf");

    private async Task<DocumentDto> UploadAndConfirm(HttpClient client, string url, string file, string name)
    {
        var upload = await client.PostAsync(url, TestOwner.File(file, name));
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        var document = (await upload.Content.ReadFromJsonAsync<DocumentDto>())!;
        Assert.Equal("recognized", document.Status);
        var confirm = await client.PutAsJsonAsync($"/api/owner/documents/{document.Id}/confirm", new ConfirmDocumentDto { Fields = document.Fields });
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
        return (await confirm.Content.ReadFromJsonAsync<DocumentDto>())!;
    }

    [Fact]
    public async Task Owner_can_change_password_with_the_current_one()
    {
        var client = factory.CreateClient();
        var name = $"pw_{Guid.NewGuid():N}"[..12];
        (await client.PostAsJsonAsync("/api/auth/register", new RegisterDto { Username = name, Password = TestOwner.Password, Name = "T" })).EnsureSuccessStatusCode();
        var wrong = await client.PutAsJsonAsync("/api/auth/password", new ChangePasswordDto { Current = "nope", Password = "NewPassw0rd!" });
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, wrong.StatusCode);
        (await client.PutAsJsonAsync("/api/auth/password", new ChangePasswordDto { Current = TestOwner.Password, Password = "NewPassw0rd!" })).EnsureSuccessStatusCode();
        var other = factory.CreateClient();
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, (await other.PostAsJsonAsync("/api/auth/login", new LoginDto { Username = name, Password = TestOwner.Password })).StatusCode);
        (await other.PostAsJsonAsync("/api/auth/login", new LoginDto { Username = name, Password = "NewPassw0rd!" })).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Car_becomes_visible_after_documents_are_confirmed_and_listed()
    {
        var client = factory.CreateClient();
        var carId = await TestOwner.CreateCarAsync(client);
        var year = DateTime.UtcNow.Year + 1;
        factory.Model.Replies["submit_document"] = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["problem"] = null, ["plate"] = "ab 123", ["make"] = "Toyota", ["model"] = "Corolla",
            ["regoExpiry"] = $"{year}-05-31", ["wofExpiry"] = $"{year}-03-31",
            ["insurer"] = "Sample", ["policyRef"] = "P-1", ["coverType"] = "商业租赁综合险", ["coversHire"] = true, ["cover"] = "车损",
            ["excess"] = "2,000", ["extraExcess"] = null, ["extraExcessEn"] = null, ["drivers"] = "21 岁以上", ["exclusions"] = "碎石路\n渡轮",
            ["policyExpiry"] = $"{year}-10-01", ["pageUse"] = "2", ["pageExcess"] = "3", ["pageDrivers"] = "4", ["pageExclusions"] = "5",
            ["tslNumber"] = "TSL-1", ["holderName"] = "Test", ["tslExpiry"] = null
        });

        await UploadAndConfirm(client, $"/api/owner/cars/{carId}/documents/rego", Photo, "rego.jpg");
        await UploadAndConfirm(client, $"/api/owner/cars/{carId}/documents/wof", Photo, "wof.jpg");
        await UploadAndConfirm(client, $"/api/owner/cars/{carId}/documents/policy", Pdf, "policy.pdf");

        var owner = (await client.GetFromJsonAsync<OwnerCarDto>($"/api/owner/cars/{carId}"))!;
        Assert.Equal("AB123", owner.Car.Plate);
        Assert.Equal(2000, owner.Car.Insurance!.Excess);
        Assert.Equal(["碎石路", "渡轮"], owner.Car.Insurance.Exclusions);
        Assert.Equal($"/api/cars/{carId}/policy", owner.Car.Insurance.Pdf);
        Assert.Equal("missing", owner.Compliance.Single(c => c.Key == "tsl").State);
        Assert.False(owner.Visible);

        await UploadAndConfirm(client, "/api/owner/documents/tsl", Photo, "tsl.jpg");
        var input = owner.Input;
        input.Listed = true;
        input.Pickups = [new PlaceDto("基督城", "Christchurch", 0)];
        var update = await client.PutAsJsonAsync($"/api/owner/cars/{carId}", input);
        Assert.True((await update.Content.ReadFromJsonAsync<OwnerCarDto>())!.Visible);

        var anonymous = factory.CreateClient();
        Assert.Contains((await anonymous.GetFromJsonAsync<List<CarDto>>("/api/cars"))!, c => c.Id == carId);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync($"/api/cars/{carId}/policy")).StatusCode);
    }

    [Fact]
    public async Task Policy_that_does_not_cover_hire_blocks_listing()
    {
        var client = factory.CreateClient();
        var carId = await TestOwner.CreateCarAsync(client);
        factory.Model.Replies["submit_document"] = """{"problem":null,"coversHire":false,"insurer":"X","policyExpiry":"2099-01-01"}""";
        await UploadAndConfirm(client, $"/api/owner/cars/{carId}/documents/policy", Pdf, "policy.pdf");
        var owner = (await client.GetFromJsonAsync<OwnerCarDto>($"/api/owner/cars/{carId}"))!;
        var policy = owner.Compliance.Single(c => c.Key == "policy");
        Assert.Equal("expired", policy.State);
        Assert.Contains("不承保出租用途", policy.Detail);
    }

    [Fact]
    public async Task Invalid_confirmed_field_is_rejected()
    {
        var client = factory.CreateClient();
        var carId = await TestOwner.CreateCarAsync(client);
        factory.Model.Replies["submit_document"] = """{"problem":null,"wofExpiry":"2027-03-31","plate":null}""";
        var document = (await (await client.PostAsync($"/api/owner/cars/{carId}/documents/wof", TestOwner.File(Photo, "wof.jpg"))).Content.ReadFromJsonAsync<DocumentDto>())!;
        var confirm = await client.PutAsJsonAsync($"/api/owner/documents/{document.Id}/confirm",
            new ConfirmDocumentDto { Fields = new() { ["wofExpiry"] = "31/03/2027" } });
        Assert.Equal(HttpStatusCode.BadRequest, confirm.StatusCode);
    }

    [Fact]
    public async Task Messages_follow_the_request_language()
    {
        var client = factory.CreateClient();
        var carId = await TestOwner.CreateCarAsync(client);
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en");
        var owner = (await client.GetFromJsonAsync<OwnerCarDto>($"/api/owner/cars/{carId}"))!;
        Assert.Equal("Please upload the insurance policy.", owner.Compliance.Single(c => c.Key == "policy").Detail);
        var guide = (await client.GetFromJsonAsync<RegistrationGuideDto>("/api/owner/guide"))!;
        Assert.Equal("Rego label", guide.Documents[0].Label);

        var bad = await client.PostAsJsonAsync("/api/owner/cars", new NewCarDto { Id = "X!", Name = "x" });
        Assert.Contains("lowercase letters", await bad.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Translate_fills_missing_english_without_saving()
    {
        var client = factory.CreateClient();
        var carId = await TestOwner.CreateCarAsync(client);
        factory.Model.Replies["submit_translation"] = """{"rules":["No smoking"],"fuelRule":"Full to full","kmIncluded":"300 km per day","places":["Queenstown Airport"]}""";
        var input = (await client.GetFromJsonAsync<OwnerCarDto>($"/api/owner/cars/{carId}"))!.Input;
        input.Rules = ["不可吸烟"];
        input.RulesEn = [];
        input.KmIncludedZh = "每天 300 公里";
        input.KmIncludedEn = "";
        input.Pickups = [new PlaceDto("皇后镇机场", "皇后镇机场", 0)];
        input.Returns = [new PlaceDto("皇后镇机场", "", 0), new PlaceDto("基督城", "Christchurch", 100)];

        var calls = factory.Model.Calls.Count;
        await client.PutAsJsonAsync($"/api/owner/cars/{carId}", input);
        Assert.Equal(calls, factory.Model.Calls.Count);

        var translated = (await (await client.PostAsJsonAsync($"/api/owner/cars/{carId}/translate", input)).Content.ReadFromJsonAsync<CarInputDto>())!;
        Assert.Equal(["No smoking"], translated.RulesEn);
        Assert.Equal("300 km per day", translated.KmIncludedEn);
        Assert.Equal("Queenstown Airport", translated.Pickups[0].En);
        Assert.Equal(["Queenstown Airport", "Christchurch"], translated.Returns.Select(p => p.En));

        var saved = (await client.GetFromJsonAsync<OwnerCarDto>($"/api/owner/cars/{carId}"))!;
        Assert.Empty(saved.Input.RulesEn);
    }

    [Fact]
    public async Task Other_owners_cannot_see_a_car()
    {
        var client = factory.CreateClient();
        var carId = await TestOwner.CreateCarAsync(client);
        var other = factory.CreateClient();
        await TestOwner.CreateCarAsync(other);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/owner/cars/{carId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/api/owner/cars")).StatusCode);
    }
}
