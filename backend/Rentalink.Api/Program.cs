using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Rentalink.Api.Data;
using Rentalink.Api.Services;
using Rentalink.Api.Services.Recognition;
using Rentalink.Api.Services.Tour;

// 仓库根目录的 .env（AI 密钥等）：不管用什么方式启动都读到；已设的环境变量优先。
var dotEnv = DotEnv.Load();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddHttpContextAccessor();
// 数字只按数字收发。控制器和 OpenAPI 文档用同一条设置，前端生成的类型才不会出现 number | string。
builder.Services.AddControllers().AddJsonOptions(options =>
{
    options.JsonSerializerOptions.NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict;
});
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict;
});
builder.Services.AddOpenApi();
builder.Services.AddDbContext<RentalinkDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Default")));
// 车内全景视频可达几 GB，上限按接口单独设（TourController），这里不限总大小。
builder.Services.Configure<KestrelServerOptions>(options => options.Limits.MaxRequestBodySize = null);

builder.Services.AddScoped<AuthSession>();
builder.Services.AddScoped<OwnedCars>();
builder.Services.AddScoped<CarPresenter>();
builder.Services.AddScoped<DocumentIntake>();
builder.Services.AddScoped<PhotoIntake>();
builder.Services.AddSingleton<AppFileStore>();

builder.Services.Configure<RecognitionOptions>(builder.Configuration.GetSection("Recognition"));
builder.Services.AddHttpClient<IVisionModel, AnthropicVisionModel>((services, http) =>
{
    http.Timeout = TimeSpan.FromSeconds(services.GetRequiredService<IOptions<RecognitionOptions>>().Value.TimeoutSeconds);
});
builder.Services.AddScoped<DocumentReader>();
builder.Services.AddScoped<PhotoChecker>();
builder.Services.AddScoped<TourReviewer>();
builder.Services.AddScoped<CarTranslator>();
builder.Services.AddScoped<LicenceReader>();
builder.Services.AddScoped<RenterMatcher>();
builder.Services.AddRentalinkRateLimits(builder.Configuration);

builder.Services.Configure<PanoOptions>(builder.Configuration.GetSection("Pano"));
builder.Services.AddSingleton<PanoTool>();
builder.Services.AddSingleton<TourQueue>();
builder.Services.AddScoped<TourProcessing>();
builder.Services.AddHostedService<TourWorker>();
builder.Services.AddSingleton<Rentalink.Api.Services.Spin.SpinQueue>();
builder.Services.AddScoped<Rentalink.Api.Services.Spin.SpinProcessing>();
builder.Services.AddHostedService<Rentalink.Api.Services.Spin.SpinWorker>();

// 登录 Cookie 的加密密钥存到磁盘（服务器上是数据卷），重启、更新后车主不用重新登录。本机不配置就用默认位置。
if (builder.Configuration["DataProtection:Keys"] is { Length: > 0 } keys)
{
    builder.Services.AddDataProtection().SetApplicationName("Rentalink").PersistKeysToFileSystem(new DirectoryInfo(keys));
}

// 服务器上 API 在 Caddy 后面（只在 Docker 内网可达）：信任它转发的访客 IP 和 https，
// 否则按 IP 限次数时所有访客都算成同一个 IP。本机开发不配置。
var behindProxy = builder.Configuration.GetValue("ReverseProxy:Enabled", false);
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 1;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "rentalink.auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = behindProxy ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
        options.SlidingExpiration = true;
        options.ExpireTimeSpan = TimeSpan.FromDays(14);
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

builder.Services.AddRequestLocalization(options =>
{
    options.SetDefaultCulture("zh").AddSupportedCultures(Text.Languages).AddSupportedUICultures(Text.Languages);
    options.FallBackToParentUICultures = true;
});

var app = builder.Build();

// 启动时把数据库升级到最新结构（本机自用，不需要另外运行 dotnet ef）。
using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<RentalinkDbContext>().Database.MigrateAsync();
}

if (args.Contains("--seed-demo"))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<RentalinkDbContext>();
    await DemoDataSeeder.ResetAsync(db, scope.ServiceProvider.GetRequiredService<AppFileStore>(), app.Environment, Console.Out);
    return;
}

if (behindProxy)
{
    app.UseForwardedHeaders();
}

app.UseRequestLocalization();
// 接口返回的文字按语言不同（?culture= 或 Accept-Language），JSON 结果不让浏览器缓存，
// 否则手机切换中英文后可能还显示旧语言。照片、视频等文件不受影响。
app.Use((context, next) =>
{
    context.Response.OnStarting(() =>
    {
        var headers = context.Response.Headers;
        if (context.Response.ContentType?.Contains("json") == true && !headers.ContainsKey("Cache-Control"))
        {
            headers.CacheControl = "no-store";
            headers.Vary = "Accept-Language";
        }
        return Task.CompletedTask;
    });
    return next();
});
// 接口文档只在本机开发时公开（前端用它生成类型）
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapControllers();
// 启动时在窗口里说清楚 AI 识别开没开（密钥不打印）
var recognition = app.Services.GetRequiredService<IOptions<RecognitionOptions>>().Value;
if (recognition.Enabled)
{
    app.Logger.LogInformation("AI recognition is ON (model {Model}).", recognition.Model);
}
else
{
    app.Logger.LogWarning("AI recognition is OFF: no Recognition__ApiKey. Put it in {Source} (copy .env.example) and restart.",
        dotEnv ?? ".env in the repository root (or the server's deploy/.env)");
}
if (!app.Environment.IsDevelopment() && string.IsNullOrWhiteSpace(app.Configuration["Auth:InviteCode"]))
{
    app.Logger.LogWarning("Auth__InviteCode is empty: anyone can register an owner account. Set it in the server .env.");
}

app.Run();

public partial class Program;
