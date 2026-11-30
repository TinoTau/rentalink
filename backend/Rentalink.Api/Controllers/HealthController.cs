using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Rentalink.Api.Services.Recognition;

namespace Rentalink.Api.Controllers;

/// <summary>健康检查：ai 表示 AI 识别开没开（有没有配密钥），密钥本身不返回。</summary>
[ApiController]
[AllowAnonymous]
[Route("api/health")]
public class HealthController(IOptions<RecognitionOptions> recognition) : ControllerBase
{
    [HttpGet]
    public IActionResult Get() => Ok(new { status = "ok", ai = recognition.Value.Enabled, model = recognition.Value.Model });
}
