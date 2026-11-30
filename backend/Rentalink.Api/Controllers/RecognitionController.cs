using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rentalink.Api.DTOs;
using Rentalink.Api.Services.Recognition;

namespace Rentalink.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/recognition")]
public class RecognitionController(IVisionModel model) : ControllerBase
{
    /// <summary>AI 是否可用。没有密钥时登记资料改为手动填写，车外照片不检查。</summary>
    [HttpGet("status")]
    public RecognitionStatusDto Status() => new(model.Enabled, model.ModelName);
}
