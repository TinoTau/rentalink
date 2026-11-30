using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Rentalink.Api.Data;
using Rentalink.Api.Models;

namespace Rentalink.Api.Services;

/// <summary>当前登录的车主。登录 Cookie 为 rentalink.auth。</summary>
public class AuthSession(RentalinkDbContext db, IHttpContextAccessor accessor)
{
    public Guid? UserId
    {
        get
        {
            var raw = accessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
            return Guid.TryParse(raw, out var id) ? id : null;
        }
    }

    public async Task<User?> GetUserAsync(CancellationToken cancellationToken = default) =>
        UserId is Guid id ? await db.Users.FindAsync([id], cancellationToken) : null;

    public async Task SignInAsync(User user)
    {
        var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Name, user.Username),
            ],
            CookieAuthenticationDefaults.AuthenticationScheme);
        // 保持登录 14 天（用着自动续期），手机浏览器被系统关掉后也不用重新登录。
        await accessor.HttpContext!.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity),
            new AuthenticationProperties { IsPersistent = true });
    }

    public Task SignOutAsync() =>
        accessor.HttpContext!.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
}
