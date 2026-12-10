using System.Collections.Concurrent;
using System.Security.Claims;
using System.Text.Json;

namespace CoupleLoveSystem.Api.Middlewares;

/// <summary>
/// 离线写队列的幂等存储。进程内保存短 TTL 响应，重复 Idempotency-Key 直接回放首次结果。
/// 注意：这是「防止同一次离线操作重放造成双写」的最后一公里，不替代业务唯一约束；
/// 多实例部署时应替换为 Redis 共享存储（当前个人项目单实例运行）。
/// </summary>
public sealed class IdempotencyStore
{
    private sealed record Entry(byte[] Body, string ContentType, int StatusCode, DateTime ExpiresAt);

    private readonly ConcurrentDictionary<string, Entry> _responses = new();
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new();
    private readonly TimeSpan _ttl = TimeSpan.FromMinutes(10);

    public async Task<(bool Hit, byte[] Body, string ContentType, int StatusCode)> TryGetAsync(
        string key,
        Func<Task<(byte[] Body, string ContentType, int StatusCode)>> create,
        CancellationToken ct)
    {
        if (_responses.TryGetValue(key, out var cached) && cached.ExpiresAt > DateTime.UtcNow)
            return (true, cached.Body, cached.ContentType, cached.StatusCode);

        var gate = _locks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            // 双重检查：等锁期间另一个同 key 请求可能已经完成。
            if (_responses.TryGetValue(key, out cached) && cached.ExpiresAt > DateTime.UtcNow)
                return (true, cached.Body, cached.ContentType, cached.StatusCode);

            var (body, contentType, status) = await create();
            if (status >= 200 && status < 300)
            {
                _responses[key] = new Entry(body, contentType, status, DateTime.UtcNow.Add(_ttl));
            }
            return (false, body, contentType, status);
        }
        finally
        {
            gate.Release();
            _locks.TryRemove(key, out _);
            // 顺手清理过期项，避免长期运行内存增长。
            foreach (var pair in _responses)
            {
                if (pair.Value.ExpiresAt <= DateTime.UtcNow) _responses.TryRemove(pair.Key, out _);
            }
        }
    }
}

/// <summary>
/// 幂等中间件：前端离线队列重放时携带 Idempotency-Key。
/// 同一用户 + 同一方法 + 同一 URL + 同一 key 在 10 分钟内只执行一次，重复请求回放首次响应。
/// 只包含已认证用户的 /api 写操作；登录/刷新/上传等不走此中间件。
/// </summary>
public class IdempotencyMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IdempotencyStore _store;

    public IdempotencyMiddleware(RequestDelegate next, IdempotencyStore store)
    {
        _next = next;
        _store = store;
    }

    public async Task InvokeAsync(HttpContext ctx, IdempotencyStore store)
    {
        if (!ShouldApply(ctx))
        {
            await _next(ctx);
            return;
        }

        var key = ctx.Request.Headers["Idempotency-Key"].ToString().Trim();
        if (string.IsNullOrWhiteSpace(key) || key.Length > 200)
        {
            await _next(ctx);
            return;
        }

        var userId = ctx.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "anon";
        var scope = $"{userId}|{ctx.Request.Method}|{ctx.Request.Path}{ctx.Request.QueryString}|{key}";

        var result = await store.TryGetAsync(scope, async () =>
        {
            var originalBody = ctx.Response.Body;
            await using var buffer = new MemoryStream();
            ctx.Response.Body = buffer;
            try
            {
                await _next(ctx);
            }
            finally
            {
                ctx.Response.Body = originalBody;
            }

            var bytes = buffer.ToArray();
            var contentType = ctx.Response.ContentType ?? "application/json; charset=utf-8";
            return (bytes, contentType, ctx.Response.StatusCode);
        }, ctx.RequestAborted);

        // 首次请求：_next 的响应被缓冲在 MemoryStream 里（为了缓存），此处必须原样写回。
        // 重复请求：直接写回放结果。两条路径都只写一次，避免响应体为空或重复。
        ctx.Response.StatusCode = result.StatusCode;
        ctx.Response.ContentType = result.ContentType;
        if (result.Body.Length > 0)
            await ctx.Response.Body.WriteAsync(result.Body, ctx.RequestAborted);
    }

    private static bool ShouldApply(HttpContext ctx)
    {
        // 匿名请求没有用户身份，无法安全分区；也不该被缓存响应。
        if (ctx.User.Identity?.IsAuthenticated != true) return false;

        var method = ctx.Request.Method;
        if (!HttpMethods.IsPost(method) && !HttpMethods.IsPut(method) && !HttpMethods.IsDelete(method))
            return false;

        var path = ctx.Request.Path.Value ?? string.Empty;
        if (!path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase)) return false;
        // 认证与上传不走幂等：登录/刷新本身会轮换凭据，上传体大且由业务侧做唯一命名。
        if (path.StartsWith("/api/auth/", StringComparison.OrdinalIgnoreCase)) return false;
        if (path.StartsWith("/api/upload", StringComparison.OrdinalIgnoreCase)) return false;
        if (path.StartsWith("/api/sync/", StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }
}
