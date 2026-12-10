using CoupleLoveSystem.Application.Services;
using CoupleLoveSystem.Core.Dtos;
using CoupleLoveSystem.Core.Result;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoupleLoveSystem.Api.Controllers;

/// <summary>阶段三 4.1：回忆自动生成。无 AI 凭据时自动降级为基于真实记录的确定性叙事。</summary>
[Route("api/memory")]
[Authorize]
public class MemoryController : BaseController
{
    private readonly MemoryService _svc;
    public MemoryController(MemoryService svc) => _svc = svc;

    [HttpGet("on-this-day")]
    public async Task<ActionResult<ApiResult<MemoryStoryDto>>> OnThisDay(CancellationToken ct)
        => Ok(ApiResult<MemoryStoryDto>.Ok(await _svc.OnThisDayAsync(DateTime.UtcNow, ct)));

    [HttpGet("monthly")]
    public async Task<ActionResult<ApiResult<MemoryStoryDto>>> Monthly([FromQuery] int? year, [FromQuery] int? month, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var y = Math.Clamp(year ?? now.Year, 2000, now.Year);
        var m = Math.Clamp(month ?? now.Month, 1, 12);
        return Ok(ApiResult<MemoryStoryDto>.Ok(await _svc.MonthlyStoryAsync(y, m, ct)));
    }
}
