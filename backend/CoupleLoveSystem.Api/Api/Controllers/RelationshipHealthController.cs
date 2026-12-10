using CoupleLoveSystem.Application.Services;
using CoupleLoveSystem.Core.Dtos;
using CoupleLoveSystem.Core.Result;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoupleLoveSystem.Api.Controllers;

/// <summary>阶段三 4.3：关系健康度趋势。只给频率/情绪/双向性描述，不给分数与排名。</summary>
[Route("api/health-relationship")]
[Authorize]
public class RelationshipHealthController : BaseController
{
    private readonly RelationshipHealthService _svc;
    public RelationshipHealthController(RelationshipHealthService svc) => _svc = svc;

    [HttpGet]
    public async Task<ActionResult<ApiResult<RelationshipHealthDto>>> Get([FromQuery] int months = 6, CancellationToken ct = default)
        => Ok(ApiResult<RelationshipHealthDto>.Ok(await _svc.GetAsync(months, ct)));

    [HttpGet("weekly")]
    public async Task<ActionResult<ApiResult<HealthReportDto>>> Weekly(CancellationToken ct)
        => Ok(ApiResult<HealthReportDto>.Ok(await _svc.WeeklyAsync(ct)));
}
