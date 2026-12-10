using CoupleLoveSystem.Core.Result;
using Microsoft.AspNetCore.Hosting;
using System.Text.Json;

namespace CoupleLoveSystem.Api.Middlewares;

/// <summary>最外层异常中间件：把业务异常转成统一 ApiResult，绝不向客户端暴露原始堆栈。</summary>
public class GlobalExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _logger;
    private readonly IWebHostEnvironment _env;

    public GlobalExceptionMiddleware(RequestDelegate next, ILogger<GlobalExceptionMiddleware> logger,
        IWebHostEnvironment env)
    {
        _next = next; _logger = logger; _env = env;
    }

    public async Task InvokeAsync(HttpContext ctx)
    {
        try
        {
            await _next(ctx);
        }
        catch (Exception ex)
        {
            // 响应已经开始发送（流式、SignalR 升级、或已写出部分主体）→ 无法再改写状态码/主体，
            // 再写会抛 InvalidOperationException 把 500 变成进程级崩溃。仅记录日志后安全返回。
            if (ctx.Response.HasStarted)
            {
                _logger.LogError(ex, "未处理异常（响应已开始，无法改写）：{Path}", ctx.Request.Path);
                return;
            }

            int code = ex switch
            {
                ForbiddenException => ErrorCode.Forbidden,
                NotFoundException => ErrorCode.NotFound,
                ConflictException => ErrorCode.Conflict,
                UnauthorizedException => ErrorCode.Unauthorized,
                RateLimitedException => ErrorCode.TooManyRequests,
                // 参数校验失败是「调用方的问题」而非服务端故障：必须返回 400 + 可读文案，
                // 否则用户填错一个时间就会看到「服务器开小差了」——既误导又不利于排查。
                // 注意：ArgumentException 的派生类（ArgumentNullException / ArgumentOutOfRangeException）
                // 也会命中此分支。其中来自框架内部的那些（如 EF 传参）语义上并非用户输入错误，
                // 因此 Controller 里应只对**显式校验**用 `throw new ArgumentException(...)`，
                // 且文案必须对用户可读、不得含内部细节。
                ArgumentException => ErrorCode.ParamInvalid,
                _ => ErrorCode.ServerError
            };

            if (code == ErrorCode.ServerError)
                _logger.LogError(ex, "未处理异常：{Path}", ctx.Request.Path);

            // 服务端错误绝不向客户端泄露内部细节（表名/列名/路径等），仅返回通用文案；详细异常已记入日志。
            // 业务异常（Forbidden/NotFound/Conflict/Unauthorized/TooManyRequests）的 Message 为开发者可控文案，可原样返回。
            var safeMessage = code == ErrorCode.ServerError
                ? "服务器开小差了，请稍后再试"
                : ex.Message;

            // 开发环境诊断：CI runner 上 Serilog 控制台/文件 sink 偶发静默（异常不入日志），
            // 导致 500 无法定位。开发环境把异常摘要放进响应头，供 CI 冒烟/本地排障读取；
            // 生产环境绝不下发，杜绝内部细节泄露。
            if (code == ErrorCode.ServerError && _env.IsDevelopment())
            {
                ctx.Response.Headers["X-Diag-Error"] =
                    Truncate($"{ex.GetType().Name}: {ex.Message}", 500).Replace("\n", " | ");
                var stack = ex.StackTrace ?? string.Empty;
                // 堆栈前段含最内层抛出行，最有用；header 有长度上限，取前 1500 字符。
                ctx.Response.Headers["X-Diag-Stack"] = Truncate(stack, 1500).Replace("\n", " | ");
            }

            try
            {
                ctx.Response.StatusCode = code;
                ctx.Response.ContentType = "application/json; charset=utf-8";
                var body = ApiResult<object>.Fail(code, safeMessage);
                await ctx.Response.WriteAsync(JsonSerializer.Serialize(body, new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase
                }));
            }
            catch (Exception writeEx)
            {
                // 写出阶段异常（如客户端已断开）绝不向上抛，避免覆盖原始异常并引发次级崩溃
                _logger.LogError(writeEx, "异常响应写出失败：{Path}", ctx.Request.Path);
            }
        }
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}
