using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace Rentalink.Api.Services;

/// <summary>
/// 不登录就能用的接口的次数上限（按 IP）：拍驾照每次都会调用一次 AI，提交申请会发给车主。
/// 超过时返回 429 和中英文说明。
/// </summary>
public static class RateLimits
{
    public const string Licence = "licence";
    public const string Submit = "submit";
    public const string Cancel = "cancel";

    public static IServiceCollection AddRentalinkRateLimits(this IServiceCollection services, IConfiguration configuration)
    {
        var licencePerHour = configuration.GetValue("RateLimits:LicencePerHour", 20);
        var submitPerHour = configuration.GetValue("RateLimits:SubmitPerHour", 10);
        return services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, cancellationToken) =>
            {
                context.HttpContext.Response.ContentType = "application/problem+json";
                await context.HttpContext.Response.WriteAsJsonAsync(new
                {
                    title = "Too many requests",
                    status = 429,
                    detail = Text.L("操作太频繁，请过一会儿再试。", "Too many attempts. Please try again later.")
                }, cancellationToken);
            };
            options.AddPolicy(Licence, http => Window(http, licencePerHour));
            options.AddPolicy(Submit, http => Window(http, submitPerHour));
            options.AddPolicy(Cancel, http => Window(http, submitPerHour));
        });
    }

    private static RateLimitPartition<string> Window(HttpContext http, int perHour) =>
        RateLimitPartition.GetFixedWindowLimiter(http.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = perHour,
            Window = TimeSpan.FromHours(1),
            QueueLimit = 0
        });
}
