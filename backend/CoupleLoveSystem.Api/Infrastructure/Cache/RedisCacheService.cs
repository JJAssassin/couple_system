using CoupleLoveSystem.Core.Options;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using System.Collections.Concurrent;
using System.Text.Json;

namespace CoupleLoveSystem.Infrastructure.Cache;

/// <summary>
/// 基于 StackExchange.Redis 的缓存实现。
/// - 复用 TokenStore 的连接配置（同 Redis 实例，独立 key 前缀 `cache:`），不另起连接池负担。
/// - Redis 不可用（连接失败 / 命令异常）时**自动降级**为进程内内存缓存，保证主流程不受影响。
/// - 健壮性要点（修复历史缺陷：Redis 不可达时每个命令等待连接超时，累积导致登录阻塞 20s+）：
///   1. 连接与命令均设短超时上限（1.5s），构造时主动 Ping 探测；
///   2. 探测失败 / 命令异常立即熔断走内存，请求路径不再等待连接超时；
///   3. 熔断冷却（15s）后由后台线程异步重连探测，不阻塞业务请求；Redis 恢复后自动回切。
/// - GetOrCreateAsync 提供「未命中才回源」语义，并用 per-key 信号量防止惊群（thundering herd）。
/// </summary>
public sealed class RedisCacheService : ICacheService, IDisposable
{
    private const int ConnectTimeoutMs = 1500;
    private const int SyncTimeoutMs = 1500;
    private static readonly TimeSpan CircuitCooldown = TimeSpan.FromSeconds(15);

    private readonly string _prefix = "cache:";
    private readonly string _configuration;
    private readonly ConcurrentDictionary<string, (string Json, DateTimeOffset Expire)> _memory = new();
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new();
    private readonly object _gate = new();

    private ConnectionMultiplexer? _mux;
    private IDatabase? _db;
    private DateTimeOffset _circuitUntil = DateTimeOffset.MinValue;
    private bool _probing;
    private bool _disposed;

    public RedisCacheService(IOptions<TokenStoreOptions> opt)
    {
        _configuration = opt.Value.Configuration;
        ProbeAndConnect(); // 同步探测一次，不可达立即降级（超时有上限）
    }

    private ConfigurationOptions BuildConfig()
    {
        var config = ConfigurationOptions.Parse(_configuration);
        config.AbortOnConnectFail = false;       // 构造期不抛异常，交由探测结果决定
        config.ConnectTimeout = ConnectTimeoutMs;
        config.SyncTimeout = SyncTimeoutMs;
        config.ConnectRetry = 0;                 // 快速失败；重试交给熔断冷却后的后台探测
        return config;
    }

    /// <summary>同步连接 + Ping 探测；成功则启用 Redis，失败则熔断走内存。</summary>
    private void ProbeAndConnect()
    {
        ConnectionMultiplexer? newMux = null;
        try
        {
            newMux = ConnectionMultiplexer.Connect(BuildConfig());
            newMux.GetDatabase().Ping(); // 主动探测，不可达在此快速失败（受 SyncTimeout 限制）
            ConnectionMultiplexer? old;
            lock (_gate)
            {
                if (_disposed) { newMux.Dispose(); return; }
                old = _mux;
                _mux = newMux;
                _db = newMux.GetDatabase();
                _circuitUntil = DateTimeOffset.MinValue; // 探测成功 → 关闭熔断
            }
            old?.Dispose();
        }
        catch
        {
            newMux?.Dispose();
            lock (_gate)
            {
                _db = null;
                _circuitUntil = DateTimeOffset.UtcNow + CircuitCooldown;
            }
        }
    }

    /// <summary>
    /// 取可用 DB；熔断中直接返回 null（走内存），冷却到期后触发后台重连探测。
    /// 探测在后台线程执行，当前请求不等待 —— 这是避免登录阻塞的关键。
    /// </summary>
    private IDatabase? UsableDb()
    {
        lock (_gate)
        {
            if (_disposed) return null;
            if (_db != null) return _db;

            if (!_probing && DateTimeOffset.UtcNow >= _circuitUntil)
            {
                _probing = true;
                _ = Task.Run(() =>
                {
                    try { ProbeAndConnect(); }
                    finally { lock (_gate) { _probing = false; } }
                });
            }
            return null;
        }
    }

    private void BreakCircuit()
    {
        lock (_gate)
        {
            _db = null;
            _circuitUntil = DateTimeOffset.UtcNow + CircuitCooldown;
        }
    }

    public async Task<T?> GetAsync<T>(string key, CancellationToken ct = default) where T : class
    {
        var full = _prefix + key;
        try
        {
            var db = UsableDb();
            if (db != null)
            {
                var v = await db.StringGetAsync(full).ConfigureAwait(false);
                if (v.HasValue) return JsonSerializer.Deserialize<T>(v!);
            }
        }
        catch
        {
            BreakCircuit(); // 命令异常 → 熔断，后续请求不再等连接超时
        }

        if (_memory.TryGetValue(full, out var m) && m.Expire > DateTimeOffset.UtcNow)
            return JsonSerializer.Deserialize<T>(m.Json);
        return null;
    }

    public async Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken ct = default) where T : class
    {
        var full = _prefix + key;
        var json = JsonSerializer.Serialize(value);
        try
        {
            var db = UsableDb();
            if (db != null)
            {
                await db.StringSetAsync(full, json, ttl).ConfigureAwait(false);
                return;
            }
        }
        catch
        {
            BreakCircuit();
        }

        _memory[full] = (json, DateTimeOffset.UtcNow + ttl);
    }

    public async Task RemoveAsync(string key, CancellationToken ct = default)
    {
        var full = _prefix + key;
        try
        {
            var db = UsableDb();
            if (db != null) await db.KeyDeleteAsync(full).ConfigureAwait(false);
        }
        catch
        {
            BreakCircuit();
        }
        _memory.TryRemove(full, out _);
    }

    public async Task<T> GetOrCreateAsync<T>(string key, TimeSpan ttl, Func<CancellationToken, Task<T>> factory, CancellationToken ct = default) where T : class
    {
        var hit = await GetAsync<T>(key, ct).ConfigureAwait(false);
        if (hit is not null) return hit;

        // per-key 信号量：并发回源时只有一个线程真正执行 factory，其余等待后取缓存结果。
        var sem = _locks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await sem.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var recheck = await GetAsync<T>(key, ct).ConfigureAwait(false); // 双重检查，避免信号量等待期间已被填充
            if (recheck is not null) return recheck;

            var val = await factory(ct).ConfigureAwait(false);
            await SetAsync(key, val, ttl, ct).ConfigureAwait(false);
            return val;
        }
        finally
        {
            sem.Release();
        }
    }

    public void Dispose()
    {
        ConnectionMultiplexer? mux;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _db = null;
            mux = _mux;
            _mux = null;
        }
        mux?.Dispose();
    }
}
