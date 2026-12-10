using CoupleLoveSystem.Api.Middlewares;
using CoupleLoveSystem.Api;
using CoupleLoveSystem.Api.Health;
using CoupleLoveSystem.Api.Hubs;
using CoupleLoveSystem.Api.Observability;
using CoupleLoveSystem.Application.AI;
using CoupleLoveSystem.Application.Realtime;
using CoupleLoveSystem.Application.Services;
using CoupleLoveSystem.Application.Notifications;
using CoupleLoveSystem.Application.Notifications.Channels;
using CoupleLoveSystem.Core.Options;
using CoupleLoveSystem.Domain.Interfaces;
using CoupleLoveSystem.Infrastructure.Persistence;
using CoupleLoveSystem.Infrastructure.Redis;
using CoupleLoveSystem.Infrastructure.Cache;
using CoupleLoveSystem.Infrastructure.Realtime;
using CoupleLoveSystem.Infrastructure.Repositories;
using CoupleLoveSystem.Core.Result;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.FileProviders;
using Microsoft.AspNetCore.StaticFiles;
using CoupleLoveSystem.Infrastructure.Email;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.IdentityModel.Tokens;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using System.IO;

var builder = WebApplication.CreateBuilder(args);

// P2-13 / 审计 7.1：数据库连接串来自 User Secrets（开发/本机）或环境变量（Docker/生产，
// ConnectionStrings__MySql），避免在 appsettings.json 落地明文密码。
// 不要再在这里手动 AddUserSecrets：CreateBuilder 已经在 Development 环境下把它插入到
// appsettings.{env}.json 之后、环境变量之前。手动再调一次会把 User Secrets 追加到配置链**末尾**，
// 静默压制环境变量（Docker/生产注入的连接串被本机 secrets 覆盖，且没有任何报错）。

// ---- Serilog ----
builder.Host.UseSerilog((ctx, cfg) =>
    cfg.ReadFrom.Configuration(ctx.Configuration)
       .Enrich.FromLogContext()
       // Kestrel 传输层会记录原始请求行（含 URL 查询串）。即便握手方案已不再在 URL 带 JWT，
       // 仍关闭其 Information 级 "Request starting" 日志，确保任何意外出现在查询串的令牌都不会落入日志。
       .MinimumLevel.Override("Microsoft.AspNetCore.Server.Kestrel", Serilog.Events.LogEventLevel.Warning));

// 放宽上传请求体上限，支持手机直拍大图（配合 ImageController.MaxFileSize = 25MB）
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 60 * 1024 * 1024);

// ---- Options ----
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection("Jwt"));
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection("Email"));
builder.Services.Configure<AiOptions>(builder.Configuration.GetSection("AI"));

// ---- DbContext (MySQL / Pomelo) ----
var conn = builder.Configuration.GetConnectionString("MySql")!;

builder.Services.AddDbContext<CoupleDbContext>((sp, opt) =>
{
    opt.UseMySql(conn, ServerVersion.AutoDetect(conn),
        my => my.MigrationsAssembly("CoupleLoveSystem.Api"));
    // 多租户隔离：把当前情侣 id 纳入 EF 模型缓存键，避免全局过滤器被内联缓存为旧值导致跨情侣串数据。
    opt.ReplaceService<IModelCacheKeyFactory, CoupleModelCacheKeyFactory>();
});
// 实时同步广播逻辑已内聚到 CoupleDbContext.SaveChanges/SaveChangesAsync 重写（保存前捕获 [Broadcast] 实体、
// 保存后读取真实 PK 再经 SyncBroadcaster 推送给对应情侣组）。不依赖 EF 的 SavedChanges 拦截器后回调，
// 跨 MySQL/InMemory 均可靠触发，且彻底移除了各 Service 里 17 处手写 NotifyAsync。

// ---- EF Repositories（泛型 + 纪念日自定义） ----
builder.Services.AddScoped(typeof(IRepository<>), typeof(EfRepository<>));
builder.Services.AddScoped<IAnniversaryRepository, AnniversaryRepository>();

// ---- Application Services ----
// ---- TokenStore：按配置切换 InMemory / Redis（Redis 接本地 Redis80）----
builder.Services.Configure<TokenStoreOptions>(builder.Configuration.GetSection("TokenStore"));
builder.Services.AddSingleton<RedisTokenStore>(); // 复用单连接
builder.Services.AddSingleton<ICacheService, RedisCacheService>(); // 首页统计/Streak 缓存（Redis，不可用时降级内存）
builder.Services.AddScoped<ITokenStore>(sp =>
{
    var opt = sp.GetRequiredService<IOptions<TokenStoreOptions>>().Value;
    if (opt.Provider.Equals("Redis", StringComparison.OrdinalIgnoreCase))
        return sp.GetRequiredService<RedisTokenStore>();
    return new InMemoryTokenStore(); // 连接失败时降级
});
builder.Services.AddScoped<AuthService>();
builder.Services.AddSingleton<HtmlSanitizerService>(); // 富文本白名单净化（无状态，单例）
builder.Services.AddSingleton<IConnectionIdentityStore, ConnectionIdentityStore>(); // SignalR 握手身份绑定（单实例）
builder.Services.AddSingleton<IPresenceRegistry, PresenceRegistry>(); // 阶段二 3.1：瞬时在线状态（不落库）
builder.Services.AddSingleton<ILocationShareRegistry, LocationShareRegistry>(); // 阶段二 3.3：会话级位置共享（显式开启 / TTL）
builder.Services.AddScoped<HomeService>();
builder.Services.AddScoped<YearReportService>(); // 年度恋爱报告（数据统计聚合）
builder.Services.AddScoped<LoginRateLimiter>(); // 登录防爆破（IP+账号双维度限速）
builder.Services.AddScoped<AnniversaryService>();
builder.Services.AddScoped<DiaryService>();
builder.Services.AddScoped<WishService>();
builder.Services.AddScoped<TodoService>();
builder.Services.AddScoped<BoardMessageService>();
builder.Services.AddScoped<QuizService>();
builder.Services.AddScoped<AlbumService>();
builder.Services.AddScoped<ConflictService>();
builder.Services.AddScoped<AccountService>();
builder.Services.AddScoped<BudgetService>();
builder.Services.AddScoped<DatePlanService>();
builder.Services.AddScoped<MessageService>();
builder.Services.AddScoped<TimelineService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<CoupleService>();
builder.Services.AddScoped<PartnerService>();
builder.Services.AddScoped<FootprintService>();
builder.Services.AddScoped<PlaceVisitService>(); // 2.3 地点足迹（坐标粗化 + 保留期遮蔽）
builder.Services.AddScoped<CollabService>(); // 阶段二 3.2：乐观锁 + 字段级协作更新
builder.Services.AddScoped<LocationShareService>(); // 阶段二 3.3：会话级位置共享 + 到达/离开提醒
builder.Services.AddScoped<QuoteService>();
builder.Services.AddScoped<SyncBroadcaster>();

// ---- 可观测性（阶段一 2.6）：OpenTelemetry 指标与链路追踪 ----
// IMeterFactory 是 .NET 8 内置；Meter 由它统一创建/缓存，避免各处 new Meter 造成重复注册。
builder.Services.AddMetrics();
builder.Services.AddSingleton<AppMetrics>();

// Tracing：开发环境导出到 Console（无需外部 collector），生产默认只埋点不导出。
// 需要对接 Jaeger/Tempo 时再加 OpenTelemetry.Exporter.OpenTelemetryProtocol 包并在此注册，
// 当前不引入该依赖，避免无 collector 环境下启动失败。
builder.Services.AddOpenTelemetry()
    .WithTracing(tracing =>
    {
        tracing
            .AddSource("CoupleLove.System")
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation();
        if (builder.Environment.IsDevelopment())
            tracing.AddConsoleExporter();
    })
    .WithMetrics(metrics =>
    {
        metrics
            .AddMeter(AppMetrics.MeterName)
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            // Prometheus 端点必须注册 exporter，否则 /metrics 没有数据
            .AddPrometheusExporter();
    });

// ---- 可观测性（阶段一 2.6）：分项健康检查 ----
// /health/live  = 进程存活（不含外部依赖，供容器 liveness 探测，避免 MySQL 抖动导致无谓重启）
// /health/ready = 就绪（含 MySQL/Redis/磁盘/通知配置，供 readiness 与监控告警）
// 检查器用 AddSingleton：它们本身无状态，且 DatabaseHealthCheck 内部自行创建 scope。
builder.Services.AddSingleton<DatabaseHealthCheck>();
builder.Services.AddSingleton<RedisHealthCheck>();
builder.Services.AddSingleton<DiskSpaceHealthCheck>();
builder.Services.AddSingleton<PushConfigHealthCheck>();
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("mysql", failureStatus: Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Unhealthy)
    .AddCheck<RedisHealthCheck>("redis", failureStatus: Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Unhealthy)
    .AddCheck<DiskSpaceHealthCheck>("disk", failureStatus: Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Degraded)
    .AddCheck<PushConfigHealthCheck>("notify", failureStatus: Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Degraded);

// ---- 邮件通知（SMTP，可选）：Email.Enabled=true 且配置 SmtpHost 时走真实 SMTP；否则安全降级为 NoOp（仅日志、不连网）----
builder.Services.AddScoped<SystemMessageEmailNotifier>();
builder.Services.AddScoped<IEmailSender>(sp =>
{
    var opt = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<EmailOptions>>().Value;
    if (opt.Enabled && !string.IsNullOrWhiteSpace(opt.SmtpHost))
        return new SmtpEmailSender(
            sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<EmailOptions>>(),
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<SmtpEmailSender>>());
    return new NoOpEmailSender(sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<NoOpEmailSender>>());
});

// ---- 通知体系（阶段一 2.1）：渠道抽象 + 偏好判定 + 编排器 ----
// 渠道按配置自动降级：未配置推送凭据时 APNs/FCM 的 Enabled=false，编排器直接跳过，
// 因此「未接推送」不会让通知体系整体失败，站内消息仍照常落库。
builder.Services.Configure<PushOptions>(builder.Configuration.GetSection("Push"));
builder.Services.AddScoped<NotificationPreferenceService>();
builder.Services.AddScoped<NotificationOrchestrator>();

// ---- 阶段三 4.1 AI：默认关闭，无凭据自动降级为确定性叙事 ----
builder.Services.AddHttpClient<ILLMProvider, OpenAiCompatibleProvider>(c =>
{
    var opt = builder.Configuration.GetSection("AI").Get<AiOptions>() ?? new AiOptions();
    c.Timeout = TimeSpan.FromSeconds(Math.Clamp(opt.TimeoutSeconds, 5, 120));
});
builder.Services.AddScoped<MemoryService>();
builder.Services.AddScoped<ConflictAssistService>();
builder.Services.AddScoped<RelationshipHealthService>();
builder.Services.AddScoped<SemanticSearchService>();

// 推送渠道用独立 HttpClient（长超时 + 连接池），避免与业务请求共用
builder.Services.AddHttpClient<ApnsPushChannel>(c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddHttpClient<FcmPushChannel>(c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddScoped<INotificationChannel>(sp => sp.GetRequiredService<ApnsPushChannel>());
builder.Services.AddScoped<INotificationChannel>(sp => sp.GetRequiredService<FcmPushChannel>());
builder.Services.AddScoped<INotificationChannel, EmailNotificationChannel>();

// ---- 定时任务（纪念日提醒 / 私密留言解锁），用托管服务替代独立 Quartz 项目，零额外依赖 ----
builder.Services.AddHostedService<ScheduledHostedService>();

// ---- 定时任务分布式锁：Redis(Provider=Redis) 跨实例互斥，否则进程内互斥，避免重复发提醒 ----
builder.Services.AddSingleton<IDistributedJobLock>(sp =>
{
    var opt = sp.GetRequiredService<IOptions<TokenStoreOptions>>().Value;
    return opt.Provider.Equals("Redis", StringComparison.OrdinalIgnoreCase)
        ? new RedisJobLock(opt.Configuration)
        : new InMemoryJobLock();
});

// ---- 生产环境强制 Redis TokenStore：禁止内存降级（多实例/重启会丢失刷新令牌）----
if (builder.Environment.IsProduction())
{
    var tsOpt = builder.Configuration.GetSection("TokenStore").Get<TokenStoreOptions>()!;
    if (!tsOpt.Provider.Equals("Redis", StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("生产环境 TokenStore.Provider 必须为 Redis，禁止 InMemory 降级。");
}

// ---- JWT（RSA 非对称优先，密钥移出 appsettings）----
// 注册 JwtKeyResolver 单例；验签密钥通过 Configure<JwtKeyResolver> 延迟从容器解析，
// 既避免注册期过早构造，也避免 BuildServiceProvider 产生重复单例副本（ASP0000）。
builder.Services.AddSingleton<JwtKeyResolver>();
builder.Services.AddHttpContextAccessor(); // 供 AuthService 在签发令牌时写入媒体访问 Cookie（P2-4）

// CI/容器从仓库根目录 dotnet run --project 时，若 appsettings.json 未被加载（ContentRoot
// 指向仓库根），Get<JwtOptions>() 会返回 null；此前用 `!` 强断言掩盖，导致 Configure
// 闭包内在请求期抛 NullReferenceException（所有请求 500）。这里显式兜底默认值，
// 保证 Issuer/Audience 与 JwtOptions 的默认值一致，不依赖配置文件读取时序。
var jwt = builder.Configuration.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
// 诊断：CI 曾因 Jwt 配置节未绑定导致 jwt=null，在请求期 JwtBearerOptions.Configure 抛 NRE（全站 500）。
// 打 startup 日志明确来源配置的绑定结果，便于核对不同环境（本地/CI/容器）一致性。
Console.WriteLine($"[JWT-DIAG] Issuer={jwt.Issuer} Audience={jwt.Audience} HasJwtSection={builder.Configuration.GetSection("Jwt").Exists()}");
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<JwtKeyResolver>((o, key) =>
    {
        o.RequireHttpsMetadata = false; // 内网 IIS 终结点已 HTTPS，此处关以方便开发
        // P2-4：<img src="/uploads/.."> 无法在请求头携带 Bearer，故允许从 HttpOnly Cookie cl_at 取令牌
        // （仅当 Authorization 头缺失时），供 /uploads 鉴权网关鉴权静态资源。
        o.Events = new JwtBearerEvents
        {
            OnMessageReceived = ctx =>
            {
                if (string.IsNullOrEmpty(ctx.Token) &&
                    !ctx.Request.Headers.ContainsKey("Authorization") &&
                    ctx.Request.Cookies.TryGetValue("cl_at", out var cookie) &&
                    !string.IsNullOrEmpty(cookie))
                {
                    ctx.Token = cookie;
                }
                return Task.CompletedTask;
            }
        };
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = key.ValidationKey,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(2)
        };
        // 注意：SignalR 中枢不再通过 ?access_token= 查询串取令牌（令牌会泄露到浏览器历史 / 服务端日志 / 代理日志）。
        // 改为「握手方案」：前端匿名建 WebSocket，再调 [Authorize] 的 /api/sync/authenticate 上报 connectionId，
        // 后端登记身份并把连接加入对应情侣组。故此处不再注入 URL 令牌。
    });

// ---- CORS：允许 Capacitor 安卓 WebView 源 https://localhost 跨域访问 API（携带凭据，用于刷新 Cookie cl_rt / cl_at）。
// 其余受信任源（如自有域名）通过配置 AllowedOrigins（逗号分隔）追加。仅影响跨域请求，同源 Web 经反代不受影响。
var allowedOrigins = new List<string> { "https://localhost" };
var extraOrigins = builder.Configuration["AllowedOrigins"];
if (!string.IsNullOrWhiteSpace(extraOrigins))
    allowedOrigins.AddRange(extraOrigins.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
builder.Services.AddCors(o => o.AddPolicy("AppCors", p => p
    .WithOrigins(allowedOrigins.ToArray())
    .AllowAnyHeader()
    .AllowAnyMethod()
    .AllowCredentials()));

builder.Services.AddAuthorization();
builder.Services.AddSignalR();
builder.Services.AddSingleton<ApiRateLimiter>(); // 速率限制（P2-1/2/3），基于 ICacheService 固定窗口计数
builder.Services.AddSingleton<IdempotencyStore>(); // 离线写队列重放的幂等响应缓存（阶段一 2.4）
builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase)
    // P2-6：模型绑定校验失败时，返回与全站一致的 ApiResult 信封（code=400 / success=false），
    // 而非默认的 ValidationProblemDetails，保证前端拦截器（依赖 body.success / body.msg）能正确提示。
    .ConfigureApiBehaviorOptions(o =>
    {
        o.InvalidModelStateResponseFactory = context =>
        {
            var fieldErrors = context.ModelState
                .Where(kv => kv.Value is not null && kv.Value.Errors.Count > 0)
                .ToDictionary(kv => kv.Key, kv => kv.Value!.Errors.Select(e => e.ErrorMessage).ToArray());
            var firstMsg = fieldErrors.Values.SelectMany(v => v).FirstOrDefault() ?? "请求参数校验失败";
            var result = ApiResult<object>.Fail(ErrorCode.ParamInvalid, firstMsg);
            result.Data = fieldErrors;
            return new BadRequestObjectResult(result);
        };
    });
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddScoped<DbSeeder>();

var app = builder.Build();

// 审计 7.6：开发环境 TokenStore 显式化。此前 Development 只在 appsettings 里写了 Redis 地址，
// 却没写 Provider，实际走的是 InMemory —— 读配置的人会误以为本地也在用 Redis。
// 现在配置里显式写 Provider=InMemory，并在启动时把生效值打到日志，避免"以为在用 Redis"的误判。
var activeTokenStore = app.Configuration.GetSection("TokenStore").Get<TokenStoreOptions>()!;
app.Logger.LogInformation(
    "TokenStore provider={Provider} (environment={Environment}). InMemory 仅用于本地开发：重启失效、多实例不共享。",
    activeTokenStore.Provider, app.Environment.EnvironmentName);

// 信任反向代理（caddy / cloudflared / nginx）转发的 X-Forwarded-Proto / X-Forwarded-For，
// 使 Request.IsHttps 反映真实 HTTPS 而非代理到本机的 HTTP。否则 AuthService 据 Request.IsHttps
// 设的刷新/媒体 Cookie 会落到 Secure=false;SameSite=Lax，APK（源 https://localhost）跨站访问时
// Cookie 不发 → 持久登录失效。
// 关键：cloudflared（隧道 ingress → backend:5199）与同 compose 网络内的 nginx 均从「容器非回环 IP」
// （172.16.0.0/12 为 docker 默认桥接网段 172.17/172.18/...）连入本服务。ForwardedHeadersOptions
// 默认仅信任回环网络，若不把该网段加入 KnownNetworks，X-Forwarded-Proto 会被整体忽略，
// Request.IsHttps 仍为 false。故此处显式把 docker 网段纳入受信任代理。
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
    KnownNetworks =
    {
        // 保留默认回环（127.0.0.1/8、::1/128），并追加 docker compose 网段
        Microsoft.AspNetCore.HttpOverrides.IPNetwork.Parse("172.16.0.0/12"),
    },
});
// 注意：必须在 UseStaticFiles / UseAuthentication 之前注册 CORS，否则静态资源（如 /app/version.json）
// 与带凭据的跨域预检（OPTIONS → [Authorize] 控制器）会在 CORS 头注入前就短路返回，
// 导致 APK（源 https://localhost）跨域 fetch 清单/接口被浏览器拦截。
app.UseCors("AppCors");

// 生产启动 fail-fast（评审 #4 残留项 P2-7 收尾）：
// 上方已强制 Provider=Redis；这里再做一次真实连通性探测——RedisTokenStore 的
// AbortOnConnectFail=false 会让应用「带病运行」到请求期才炸（刷新令牌读写失败），
// 多实例部署下尤其隐蔽。启动时探测失败直接拒绝启动，报错信息含配置地址便于排查。
if (app.Environment.IsProduction())
{
    var redis = app.Services.GetRequiredService<RedisTokenStore>();
    if (!redis.Ping())
        throw new InvalidOperationException(
            "生产环境 Redis 不可达（TokenStore:Configuration="
            + app.Configuration["TokenStore:Configuration"]
            + "），拒绝启动：refresh token 需跨实例共享，请先恢复 Redis 再启动。");
}

// 启动期：应用待执行的 EF 迁移（建/改表，替代原先的 EnsureCreated + 手搓 ALTER），再执行幂等数据种子。
// 改用 Migrations 后，启动日志不再出现 ALTER ... ADD COLUMN [ERR] 噪音，schema 演进可版本化。
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<CoupleDbContext>();
    await db.Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<DbSeeder>().SeedAsync();
}

// ---- Pipeline（顺序：静态文件 -> Swagger -> 异常 -> 认证 -> 授权 -> 路由） ----

// P2-4：/uploads 此前在认证前即可公开读取，任何拿到 GUID 链接的人都能下载私密照片。
// 现要求请求已认证（Authorization 头 或 cl_at Cookie），未认证一律 401，且不会触达下方静态文件托管。
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/uploads", StringComparison.OrdinalIgnoreCase))
    {
        var authResult = await ctx.AuthenticateAsync(JwtBearerDefaults.AuthenticationScheme);
        if (!authResult.Succeeded)
        {
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }
    }
    await next();
});

app.UseStaticFiles(); // 提供 wwwroot 静态资源（Swagger 等）

// 显式托管 /uploads：上传图片落盘于 WebRootPath??ContentRootPath/uploads，
// 而默认 UseStaticFiles 仅在 wwwroot 存在时托管，bin 下缺 wwwroot 会导致图片 404。
// 这里用 PhysicalFileProvider 直接映射该目录，确保头像/封面/相册图可访问。
var uploadsRoot = Path.Combine(app.Environment.WebRootPath ?? app.Environment.ContentRootPath, "uploads");
if (!Directory.Exists(uploadsRoot)) Directory.CreateDirectory(uploadsRoot);
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(uploadsRoot),
    RequestPath = "/uploads",
    OnPrepareResponse = ctx =>
    {
        // 禁止上传目录内的脚本被执行，降低风险
        var ext = Path.GetExtension(ctx.File.Name);
        if (ext.Equals(".js", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".exe", StringComparison.OrdinalIgnoreCase))
            ctx.Context.Response.StatusCode = 404;
    }
});

// 托管 /app：version.json（前端 AppUpdatePrompt 检测更新）+ our-little-world-release.apk（应用内 OTA 下载）
// 解析 wwwroot/app：优先 WebRootPath；若从 bin 目录启动（dev 常见），bin 下并无 wwwroot，
// 则回退到项目根 wwwroot（ContentRoot 向上三级：bin/Debug/net8.0 -> 项目根）。生产发布时 WebRootPath 即指向发布目录 wwwroot，沿用首选。
var wwwRootForApp = app.Environment.WebRootPath ?? app.Environment.ContentRootPath;
string[] candidateAppRoots =
{
    Path.Combine(wwwRootForApp, "app"),
    Path.Combine(app.Environment.ContentRootPath, "wwwroot", "app"),
    Path.Combine(app.Environment.ContentRootPath, "..", "..", "..", "wwwroot", "app"),
};
string appRoot = candidateAppRoots[0];
foreach (var c in candidateAppRoots)
{
    if (Directory.Exists(c) && Directory.GetFiles(c).Length > 0)
    {
        appRoot = c;
        break;
    }
}
if (!Directory.Exists(appRoot)) Directory.CreateDirectory(appRoot);
var appContentTypeProvider = new FileExtensionContentTypeProvider();
// .apk 不在默认 MIME 映射内，UseStaticFiles 默认会 404；显式注册以便 OTA 下载可正常返回安装包。
appContentTypeProvider.Mappings[".apk"] = "application/vnd.android.package-archive";
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(appRoot),
    RequestPath = "/app",
    ContentTypeProvider = appContentTypeProvider,
    OnPrepareResponse = ctx =>
    {
        // 版本文件需可缓存但前端加了 cache: 'no-store'，此处不过度限制
        var ext = Path.GetExtension(ctx.File.Name);
        if (ext.Equals(".json", StringComparison.OrdinalIgnoreCase))
        {
            ctx.Context.Response.ContentType = "application/json";
        }
    }
});

if (app.Environment.IsDevelopment())
{
    app.UseSwagger(); app.UseSwaggerUI();
}
app.UseMiddleware<GlobalExceptionMiddleware>();
app.UseMiddleware<AccessTokenScrubMiddleware>(); // 防御性脱敏：摘除任何 ?access_token=，防令牌写入日志
app.UseMiddleware<SecurityHeadersMiddleware>(); // 安全响应头：HSTS / CSP / X-Frame-Options / nosniff 等
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<RateLimitMiddleware>(); // 三档限速（P2-1/2/3）：刷新/绑定按IP、导出按用户，超限429
app.UseCoupleScope(); // 在每个请求中写入当前情侣空间（CoupleContext.Current），供隔离过滤与盖章使用
app.UseMiddleware<IdempotencyMiddleware>(); // 幂等写重放：同一 Idempotency-Key 在 TTL 内只执行一次
app.MapControllers();
app.MapHub<SyncHub>("/hub/sync");

// ---- 可观测性端点（阶段一 2.6）----
// liveness 不挂任何检查器：只回答「进程是否还在」，避免数据库抖动触发容器无限重启。
// readiness 挂全部检查器：MySQL/Redis 不可达 → 503；磁盘不足/通知未配置 → 200 但 status=Degraded。
// 均不写原始异常（可能含连接串），只输出检查器给定的安全描述。
var healthOptions = new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    ResponseWriter = async (ctx, report) =>
    {
        ctx.Response.ContentType = "application/json; charset=utf-8";
        var entries = report.Entries.Select(e => new
        {
            name = e.Key,
            status = e.Value.Status.ToString(),
            description = e.Value.Description,
            durationMs = Math.Round(e.Value.Duration.TotalMilliseconds, 1)
        });
        var body = new
        {
            status = report.Status.ToString(),
            checkedAt = DateTime.UtcNow,
            totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 1),
            entries
        };
        await ctx.Response.WriteAsJsonAsync(body);
    }
};
app.MapHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => false,   // 不含任何检查器：纯进程存活
    ResponseWriter = healthOptions.ResponseWriter
}).AllowAnonymous();
app.MapHealthChecks("/health/ready", healthOptions).AllowAnonymous();

// Prometheus 抓取端点（阶段一 2.6）：由 OpenTelemetry.Exporter.Prometheus.AspNetCore 提供。
// 只输出指标名/标签/数值，不含任何用户数据或令牌。
app.MapPrometheusScrapingEndpoint("/metrics").AllowAnonymous();

app.Run();

public partial class Program { } // 供集成测试引用
