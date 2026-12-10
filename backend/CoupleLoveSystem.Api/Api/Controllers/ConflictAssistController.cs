using CoupleLoveSystem.Application.Services;
using CoupleLoveSystem.Core.Dtos;
using CoupleLoveSystem.Core.Result;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoupleLoveSystem.Api.Controllers;

/// <summary>阶段三 4.2：矛盾沟通辅助。只给描述性草稿；高危信号转介专业求助；采纳需人工确认。</summary>
[Route("api/conflict/assist")]
[Authorize]
public class ConflictAssistController : BaseController
{
    private readonly ConflictAssistService _svc;
    public ConflictAssistController(ConflictAssistService svc) => _svc = svc;

    [HttpGet("{id:long}")]
    public async Task<IActionResult> Get(long id, CancellationToken ct)
    {
        var dto = await _svc.AssistAsync(id, CurrentUserId, ct);
        return dto is null
            ? NotFound(ApiResults.Fail(ErrorCode.NotFound, "矛盾记录不存在"))
            : Ok(ApiResult<ConflictAssistDto>.Ok(dto));
    }

    [HttpGet("patterns")]
    public async Task<ActionResult<ApiResult<ConflictPatternDto>>> Patterns(CancellationToken ct)
        => Ok(ApiResult<ConflictPatternDto>.Ok(await _svc.PatternsAsync(ct)));

    [HttpPost("{id:long}/accept")]
    public async Task<IActionResult> Accept(long id, [FromBody] AcceptRuleDraftReq req, CancellationToken ct)
    {
        var ok = await _svc.AcceptDraftAsync(id, req.Draft, CurrentUserId, ct);
        return ok
            ? Ok(ApiResults.Ok(new { }, "已保存为你们的相处约定"))
            : BadRequest(ApiResults.Fail(ErrorCode.ParamInvalid, "草稿为空或记录不存在"));
    }
}
