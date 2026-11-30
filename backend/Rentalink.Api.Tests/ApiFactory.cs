using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rentalink.Api.DTOs;
using Rentalink.Api.Services.Recognition;
using Rentalink.Api.Services.Tour;

namespace Rentalink.Api.Tests;

/// <summary>
/// 测试用本机数据库里单独的一个库（rentalink_test，启动时自动建表），上传的文件放在临时目录：
/// 不会在网站自己的数据库和 App_Data 里留下测试车主和「测试车」。每个测试注册自己的车主和车，互不影响。
/// AI 换成 <see cref="FakeVisionModel"/>，不请求外部接口；不启动全景处理的后台任务。
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    public FakeVisionModel Model { get; } = new();

    /// <summary>网站的连接串换成同一台数据库上的 rentalink_test 库。</summary>
    private static string TestDatabase()
    {
        var site = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"), optional: true)
            .AddEnvironmentVariables()
            .Build()
            .GetConnectionString("Default") ?? "Host=localhost;Port=5434;Database=rentalink;Username=rentalink;Password=rentalink";
        return new Npgsql.NpgsqlConnectionStringBuilder(site) { Database = "rentalink_test" }.ConnectionString;
    }

    private static readonly string Files = Path.Combine(Path.GetTempPath(), "rentalink-tests", Guid.NewGuid().ToString("N"));

    private static readonly object Gate = new();

    /// <summary>一个一个启动：第一次跑时测试库是新建的，几个测试类同时建表会冲突。</summary>
    protected override IHost CreateHost(IHostBuilder builder)
    {
        lock (Gate)
        {
            return base.CreateHost(builder);
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder
            .UseSetting("ConnectionStrings:Default", TestDatabase())
            .UseSetting("Files:Root", Files)
            // 测试里一个类会提交、取消很多次申请，限流放宽（限流本身不在这里测）
            .UseSetting("RateLimits:SubmitPerHour", "1000")
            .UseSetting("RateLimits:LicencePerHour", "1000")
            .ConfigureServices(services =>
        {
            services.Remove(services.Single(s => s.ServiceType == typeof(IHostedService) && s.ImplementationType == typeof(TourWorker)));
            services.RemoveAll<IVisionModel>();
            services.AddSingleton<IVisionModel>(Model);
        });
}

internal static class ServiceCollectionExtensions
{
    public static void RemoveAll<T>(this IServiceCollection services)
    {
        foreach (var descriptor in services.Where(s => s.ServiceType == typeof(T)).ToList())
        {
            services.Remove(descriptor);
        }
    }
}

/// <summary>按工具名返回预设的结构化结果；Enabled 可切换来测试「没有配置 AI」。</summary>
public sealed class FakeVisionModel : IVisionModel
{
    public bool Enabled { get; set; } = true;

    public string ModelName => "fake";

    public Dictionary<string, string> Replies { get; } = [];

    public List<string> Calls { get; } = [];

    public Task<VisionReply> RunAsync(string system, IReadOnlyList<VisionPart> parts, string toolName, string toolDescription, JsonObject toolSchema, CancellationToken cancellationToken)
    {
        Calls.Add(toolName);
        if (!Replies.TryGetValue(toolName, out var json))
        {
            throw new VisionModelException($"测试没有为 {toolName} 准备回答。", $"No test reply for {toolName}.");
        }

        return Task.FromResult(new VisionReply(JsonDocument.Parse(json).RootElement.Clone(), ModelName, 0, 0));
    }
}

public static class TestOwner
{
    public const string Password = "Passw0rd!";

    /// <summary>注册一位新车主（已登录），建一台车，返回车的短名。</summary>
    public static async Task<string> CreateCarAsync(HttpClient client)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var register = await client.PostAsJsonAsync("/api/auth/register", new RegisterDto { Username = $"owner_{suffix}", Password = Password, Name = "测试车主" });
        register.EnsureSuccessStatusCode();
        var create = await client.PostAsJsonAsync("/api/owner/cars", new NewCarDto { Id = $"t-{suffix}", Name = "测试车" });
        create.EnsureSuccessStatusCode();
        return $"t-{suffix}";
    }

    public static MultipartFormDataContent File(string path, string fileName)
    {
        var content = new MultipartFormDataContent();
        content.Add(new ByteArrayContent(System.IO.File.ReadAllBytes(path)), "file", fileName);
        return content;
    }
}
