using CoupleLoveSystem.Application.Services;
using CoupleLoveSystem.Core.Dtos;
using CoupleLoveSystem.Core.Result;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoupleLoveSystem.Api.Controllers;

[Route("api/placevisit")]
[Authorize]
public class PlaceVisitController : BaseController
{
    private readonly PlaceVisitService _svc;
    public PlaceVisitController(PlaceVisitService svc) => _svc = svc;

    [HttpGet("list")]
    public async Task<ActionResult<ApiResult<List<PlaceVisitDto>>>> List([FromQuery] int retentionDays = PlaceVisitService.DefaultRetentionDays, CancellationToken ct = default) =>
        Ok(ApiResult<List<PlaceVisitDto>>.Ok(await _svc.ListAsync(NormalizeRetention(retentionDays), ct)));

    [HttpGet("stats")]
    public async Task<ActionResult<ApiResult<PlaceVisitStatsDto>>> Stats([FromQuery] int retentionDays = PlaceVisitService.DefaultRetentionDays, CancellationToken ct = default) =>
        Ok(ApiResult<PlaceVisitStatsDto>.Ok(await _svc.StatsAsync(NormalizeRetention(retentionDays), ct)));

    [HttpPost("create")]
    public async Task<ActionResult<ApiResult<PlaceVisitDto>>> Create([FromBody] PlaceVisitReq req, CancellationToken ct = default) =>
        Ok(ApiResult<PlaceVisitDto>.Ok(await _svc.CreateAsync(req, CurrentUserId, ct)));

    [HttpPut("update/{id:long}")]
    public async Task<ActionResult<ApiResult<PlaceVisitDto>>> Update(long id, [FromBody] PlaceVisitReq req, CancellationToken ct = default) =>
        Ok(ApiResult<PlaceVisitDto>.Ok(await _svc.UpdateAsync(id, req, CurrentUserId, ct)));

    [HttpDelete("delete")]
    public async Task<ActionResult<ApiResult<object>>> Delete([FromQuery] long id, CancellationToken ct = default)
    {
        await _svc.DeleteAsync(id, CurrentUserId, ct);
        return Ok(ApiResults.Ok(new { }, "已删除"));
    }

    [HttpPost("purge")]
    public async Task<ActionResult<ApiResult<object>>> Purge(CancellationToken ct = default)
    {
        var cleared = await _svc.PurgeLocationsAsync(CurrentUserId, ct);
        return Ok(ApiResults.Ok(new { cleared }, $"已清除 {cleared} 条位置信息"));
    }

    /// <summary>0=永久保留；负数/超长值一律收敛到默认值，避免用超大整数绕过遮蔽。</summary>
    private static int NormalizeRetention(int days) => days switch
    {
        < 0 => PlaceVisitService.DefaultRetentionDays,
        > 3650 => 3650,
        _ => days
    };
}
