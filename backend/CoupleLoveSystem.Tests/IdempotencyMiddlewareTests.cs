using System.IO;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using CoupleLoveSystem.Api.Middlewares;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace CoupleLoveSystem.Tests;

/// <summary>
/// 离线写队列重放的幂等保障：同 key 只执行一次，不同 key / 匿名请求不受影响。
/// </summary>
public class IdempotencyMiddlewareTests
{
    private static DefaultHttpContext BuildContext(string key, bool authenticated = true)
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Method = HttpMethods.Post;
        ctx.Request.Path = "/api/diary/create";
        ctx.Request.Headers["Idempotency-Key"] = key;
        ctx.Response.Body = new MemoryStream();
        if (authenticated)
        {
            ctx.User = new ClaimsPrincipal(new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.NameIdentifier, "42") }, "Test"));
        }
        return ctx;
    }

    private static string ReadBody(HttpContext ctx)
    {
        ctx.Response.Body.Position = 0;
        using var reader = new StreamReader(ctx.Response.Body, Encoding.UTF8, leaveOpen: true);
        return reader.ReadToEnd();
    }

    private static async Task InvokeAsync(DefaultHttpContext ctx, IdempotencyStore store, RequestDelegate next)
    {
        var middleware = new IdempotencyMiddleware(next, store);
        await middleware.InvokeAsync(ctx, store);
    }

    [Fact]
    public async Task 同一幂等键_只执行一次并回放首次响应()
    {
        var store = new IdempotencyStore();
        var calls = 0;
        RequestDelegate next = async ctx =>
        {
            calls++;
            ctx.Response.StatusCode = StatusCodes.Status200OK;
            ctx.Response.ContentType = "application/json; charset=utf-8";
            await ctx.Response.WriteAsync("{\"success\":true,\"data\":{\"id\":9}}");
        };

        var first = BuildContext("idem-1");
        var second = BuildContext("idem-1");
        await InvokeAsync(first, store, next);
        await InvokeAsync(second, store, next);

        Assert.Equal(1, calls);
        Assert.Equal("{\"success\":true,\"data\":{\"id\":9}}", ReadBody(first));
        Assert.Equal("{\"success\":true,\"data\":{\"id\":9}}", ReadBody(second));
    }

    [Fact]
    public async Task 不同幂等键_各自执行一次()
    {
        var store = new IdempotencyStore();
        var calls = 0;
        RequestDelegate next = async ctx =>
        {
            calls++;
            await ctx.Response.WriteAsync($"{{\"n\":{calls}}}");
        };

        await InvokeAsync(BuildContext("a"), store, next);
        await InvokeAsync(BuildContext("b"), store, next);

        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task 匿名请求_跳过幂等直接放行()
    {
        var store = new IdempotencyStore();
        var calls = 0;
        RequestDelegate next = async ctx =>
        {
            calls++;
            await ctx.Response.WriteAsync("ok");
        };

        await InvokeAsync(BuildContext("anon-key", authenticated: false), store, next);
        await InvokeAsync(BuildContext("anon-key", authenticated: false), store, next);

        Assert.Equal(2, calls);
    }
}
