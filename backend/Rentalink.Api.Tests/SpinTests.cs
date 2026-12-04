using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Rentalink.Api.DTOs;

namespace Rentalink.Api.Tests;

public class SpinTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly byte[] Jpeg = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "sample.jpg"));

    private static MultipartFormDataContent Frames(int count, string type = "image/jpeg")
    {
        var form = new MultipartFormDataContent();
        for (var i = 0; i < count; i++)
        {
            var part = new ByteArrayContent(Jpeg);
            part.Headers.ContentType = new MediaTypeHeaderValue(type);
            form.Add(part, "frames", $"{i:000}.jpg");
        }

        return form;
    }

    [Fact]
    public async Task Frames_are_checked_queued_and_a_failed_build_reports_why()
    {
        var client = factory.CreateClient();
        var carId = await TestOwner.CreateCarAsync(client);
        var state = (await client.GetFromJsonAsync<SpinStateDto>($"/api/owner/cars/{carId}/spin"))!;
        Assert.Null(state.Spin);
        Assert.False(state.Building);
        Assert.NotEmpty(state.Guide);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync($"/api/owner/cars/{carId}/spin", Frames(5))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync($"/api/owner/cars/{carId}/spin", Frames(30, "image/png"))).StatusCode);

        // 30 张一模一样的画面：能排队，但 Python 会发现画面没有移动，处理失败并说明原因
        var queued = await client.PostAsync($"/api/owner/cars/{carId}/spin", Frames(30));
        queued.EnsureSuccessStatusCode();
        Assert.True((await queued.Content.ReadFromJsonAsync<SpinStateDto>())!.Building);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/owner/cars/{carId}/spin", Frames(30))).StatusCode);

        for (var i = 0; i < 120; i++)
        {
            await Task.Delay(500);
            state = (await client.GetFromJsonAsync<SpinStateDto>($"/api/owner/cars/{carId}/spin"))!;
            if (!state.Building)
            {
                break;
            }
        }

        Assert.False(state.Building);
        Assert.Null(state.Spin);
        Assert.False(string.IsNullOrEmpty(state.Error));
        Assert.Equal(HttpStatusCode.NotFound, (await factory.CreateClient().GetAsync($"/api/cars/{carId}/spin/full/0")).StatusCode);

        // 别人的车看不到也改不了
        var other = factory.CreateClient();
        await TestOwner.CreateCarAsync(other);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/owner/cars/{carId}/spin")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.DeleteAsync($"/api/owner/cars/{carId}/spin")).StatusCode);
    }
}
