using CoupleLoveSystem.Application.Services;
using CoupleLoveSystem.Core.Dtos;
using CoupleLoveSystem.Core.Result;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoupleLoveSystem.Api.Controllers;

/// <summary>
/// 阶段二 3.2 实时协作入口：先 GET 拿版本，再用版本做条件写入。
/// 409 响应体携带服务端最新快照，前端据此做字段级三方合并后提示人工裁决。
/// </summary>
[Route("api/collab")]
[Authorize]
public class CollabController : BaseController
{
    private readonly CollabService _svc;
    public CollabController(CollabService svc) => _svc = svc;

    [HttpGet("{module}/{id:long}")]
    public async Task<IActionResult> Get(string module, long id, CancellationToken ct)
    {
        if (!CollabService.IsSupported(module))
            return BadRequest(ApiResults.Fail(ErrorCode.ParamInvalid, "不支持的协作模块"));
        var snapshot = await _svc.GetAsync(module, id, CurrentUserId, ct);
        return snapshot is null
            ? NotFound(ApiResults.Fail(ErrorCode.NotFound, "内容不存在或无权访问"))
            : Ok(ApiResult<CollabSnapshotDto>.Ok(snapshot));
    }

    [HttpPut("{module}/{id:long}")]
    public async Task<IActionResult> Update(string module, long id, [FromBody] CollabUpdateReq req, CancellationToken ct)
    {
        if (!CollabService.IsSupported(module))
            return BadRequest(ApiResults.Fail(ErrorCode.ParamInvalid, "不支持的协作模块"));
        if (string.IsNullOrWhiteSpace(req?.Version))
            return BadRequest(ApiResults.Fail(ErrorCode.ParamInvalid, "缺少版本号"));

        var result = await _svc.UpdateAsync(module, id, req.Version, req.Fields, CurrentUserId, ct);
        switch (result.Status)
        {
            case CollabStatus.Ok:
                return Ok(ApiResult<CollabSnapshotDto>.Ok(result.Snapshot!, "已协作更新"));
            case CollabStatus.NotFound:
                return NotFound(ApiResults.Fail(ErrorCode.NotFound, "内容不存在或无权访问"));
            case CollabStatus.Forbidden:
                return StatusCode(StatusCodes.Status403Forbidden,
                    ApiResults.Fail(ErrorCode.Forbidden, "该内容不允许当前操作"));
            case CollabStatus.Conflict:
                var payload = ApiResult<CollabSnapshotDto>.Fail(ErrorCode.Conflict, "内容已被对方更新，请确认后重试");
                payload.Data = result.Snapshot;
                return Conflict(payload);
            default:
                return StatusCode(StatusCodes.Status500InternalServerError,
                    ApiResults.Fail(ErrorCode.ServerError, "协作更新失败"));
        }
    }
}
