using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rentalink.Api.Data;
using Rentalink.Api.DTOs;
using Rentalink.Api.Models;
using Rentalink.Api.Services;

namespace Rentalink.Api.Controllers;

/// <summary>车主账户。租户不注册、不登录。</summary>
[ApiController]
[Route("api/auth")]
public class AuthController(RentalinkDbContext db, AuthSession session, IConfiguration configuration) : ControllerBase
{
    [AllowAnonymous]
    [HttpPost("register")]
    public async Task<ActionResult<SessionUserDto>> Register(RegisterDto request, CancellationToken cancellationToken)
    {
        var invite = configuration["Auth:InviteCode"];
        if (!string.IsNullOrEmpty(invite) && request.InviteCode?.Trim() != invite)
        {
            return this.Invalid(Text.L("邀请码不对。", "Wrong invite code."));
        }

        var username = request.Username.Trim();
        if (username.Length is < 3 or > 50)
        {
            return this.Invalid(Text.L("用户名 3 到 50 个字符。", "Username must be 3–50 characters."));
        }

        if (request.Password.Length < 8)
        {
            return this.Invalid(Text.L("密码至少 8 位。", "Password must be at least 8 characters."));
        }

        var name = request.Name.Trim();
        if (name.Length is < 1 or > 100)
        {
            return this.Invalid(Text.L("称呼 1 到 100 字。", "Display name must be 1–100 characters."));
        }

        var lower = username.ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Username.ToLower() == lower, cancellationToken))
        {
            return this.Invalid(Text.L("用户名已被使用。", "That username is taken."));
        }

        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = username,
            PasswordHash = PasswordHashing.Hash(request.Password),
            Name = name,
            CreatedAt = DateTimeOffset.UtcNow
        };
        db.Users.Add(user);
        await db.SaveChangesAsync(cancellationToken);
        await session.SignInAsync(user);
        return Ok(ToSession(user));
    }

    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<ActionResult<SessionUserDto>> Login(LoginDto request, CancellationToken cancellationToken)
    {
        var lower = request.Username.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Username.ToLower() == lower, cancellationToken);
        if (user is null || !PasswordHashing.Verify(request.Password, user.PasswordHash))
        {
            return this.Invalid(Text.L("用户名或密码不对。", "Wrong username or password."));
        }

        await session.SignInAsync(user);
        return Ok(ToSession(user));
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await session.SignOutAsync();
        return NoContent();
    }

    [HttpGet("me")]
    public async Task<ActionResult<SessionUserDto>> Me(CancellationToken cancellationToken)
    {
        var user = await session.GetUserAsync(cancellationToken);
        return user is null ? Unauthorized() : Ok(ToSession(user));
    }

    [HttpPut("profile")]
    public async Task<ActionResult<SessionUserDto>> UpdateProfile(ProfileDto request, CancellationToken cancellationToken)
    {
        var user = await session.GetUserAsync(cancellationToken);
        if (user is null)
        {
            return Unauthorized();
        }

        var name = request.Name.Trim();
        if (name.Length is < 1 or > 100)
        {
            return this.Invalid(Text.L("称呼 1 到 100 字。", "Display name must be 1–100 characters."));
        }

        user.Name = name;
        user.FullName = request.FullName.Trim();
        user.TradingName = request.TradingName.Trim();
        user.Address = request.Address.Trim();
        user.Phone = request.Phone.Trim();
        user.Email = request.Email.Trim();
        await db.SaveChangesAsync(cancellationToken);
        return Ok(ToSession(user));
    }

    /// <summary>改密码（要输入现在的密码；新密码至少 8 位）。</summary>
    [HttpPut("password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordDto request, CancellationToken cancellationToken)
    {
        var user = await session.GetUserAsync(cancellationToken);
        if (user is null)
        {
            return Unauthorized();
        }

        if (!PasswordHashing.Verify(request.Current, user.PasswordHash))
        {
            return this.Invalid(Text.L("现在的密码不对。", "The current password is wrong."));
        }

        if (request.Password.Length < 8)
        {
            return this.Invalid(Text.L("新密码至少 8 位。", "The new password must be at least 8 characters."));
        }

        user.PasswordHash = PasswordHashing.Hash(request.Password);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    public static SessionUserDto ToSession(User user) => new(
        user.Id, user.Username, user.Name, user.FullName, user.TradingName, user.Address, user.Phone, user.Email, user.TslNumber, user.TslExpiry);
}
