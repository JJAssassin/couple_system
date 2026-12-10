using CoupleLoveSystem.Application.Services;
using CoupleLoveSystem.Core.Dtos;
using CoupleLoveSystem.Core.Result;
using CoupleLoveSystem.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoupleLoveSystem.Api.Controllers;

/// <summary>
/// 阶段二 3.3 会话级位置共享：默认关闭、显式开启、时长封顶、随时可停。
/// 所有接口只读当前 JWT 的用户与情侣空间，不接受前端传入的 userId / coupleId。
/// </summary>
[Route("api/locationshare")]
[Authorize]
public class LocationShareController : BaseController
{
    private readonly LocationShareService _svc;
    public LocationShareController(LocationShareService svc) => _svc = svc;

    [HttpGet]
    public ActionResult<ApiResult<LocationShareDto?>> Get()
        => Ok(ApiResult<LocationShareDto?>.Ok(_svc.Get(CoupleContext.Current)));

    [HttpPost("start")]
    public async Task<IActionResult> Start([FromBody] LocationShareReq req, CancellationToken ct)
    {
        var dto = await _svc.StartAsync(req, CurrentUserId, CoupleContext.Current, ct);
        return dto is null
            ? BadRequest(ApiResults.Fail(ErrorCode.ParamInvalid, "尚未绑定情侣空间"))
            : Ok(ApiResult<LocationShareDto>.Ok(dto, "位置共享已开启，到点自动结束"));
    }

    [HttpPut("update")]
    public async Task<IActionResult> Update([FromBody] LocationShareReq req, CancellationToken ct)
    {
        var dto = await _svc.UpdateAsync(req, CurrentUserId, CoupleContext.Current, ct);
        return dto is null
            ? NotFound(ApiResults.Fail(ErrorCode.NotFound, "没有进行中的位置共享会话"))
            : Ok(ApiResult<LocationShareDto>.Ok(dto));
    }

    [HttpPost("stop")]
    public async Task<IActionResult> Stop(CancellationToken ct)
    {
        await _svc.StopAsync(CurrentUserId, CoupleContext.Current, ct);
        return Ok(ApiResults.Ok(new { }, "已停止位置共享"));
    }

    /// <summary>到达 / 离开提醒：由本机地理围栏判定后调用，服务端只发地点名，不传坐标。</summary>
    [HttpPost("event")]
    public async Task<IActionResult> Event([FromBody] GeofenceEventReq req, CancellationToken ct)
    {
        var kind = req.Kind?.Trim().ToLowerInvariant();
        if (kind is not ("arrive" or "leave"))
            return BadRequest(ApiResults.Fail(ErrorCode.ParamInvalid, "事件类型只能是 arrive 或 leave"));
        await _svc.RaiseGeofenceEventAsync(kind, req.PlaceName, CurrentUserId, CoupleContext.Current, ct);
        return Ok(ApiResults.Ok(new { }, "提醒已发送"));
    }
}
