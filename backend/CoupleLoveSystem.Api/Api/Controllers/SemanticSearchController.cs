using CoupleLoveSystem.Application.Services;
using CoupleLoveSystem.Core.Dtos;
using CoupleLoveSystem.Core.Result;
using CoupleLoveSystem.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoupleLoveSystem.Api.Controllers;

/// <summary>阶段三 4.4：自然语言检索。索引显式继承 CoupleId 与 PermissionType，绝不跨情侣/跨私密权限。</summary>
[Route("api/search")]
[Authorize]
public class SemanticSearchController : BaseController
{
    private readonly SemanticSearchService _svc;
    public SemanticSearchController(SemanticSearchService svc) => _svc = svc;

    [HttpGet("semantic")]
    public async Task<ActionResult<ApiResult<List<SearchHitDto>>>> Search([FromQuery] string q, [FromQuery] int top = 8, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(q))
            return BadRequest(ApiResults.Fail(ErrorCode.ParamInvalid, "请输入要搜索的内容"));
        var hits = await _svc.SearchAsync(q, CurrentUserId, CoupleContext.Current, top, ct);
        return Ok(ApiResult<List<SearchHitDto>>.Ok(hits));
    }
}
