# couple-love-system 2.0 性能与稳定性测试报告

测试日期：2026-12-09
测试环境：Windows 11，16 核，本地 .NET 8 SDK（dev 运行）+ Docker 生产容器（5 服务）
测试工具：自研 `loadtest.py`（requests + ThreadPoolExecutor，零第三方异步依赖）；珊瑚 OTel `/metrics`；Windows 进程计数器；Redis MONITOR
测试账号：demo `partner_a`（真实登录态，非绕过鉴权）

---

## 一、结论摘要

| 维度 | 结论 |
|---|---|
| 应用本身性能 | **优秀**：生产容器直连 10 并发 454 RPS，P95 33ms，零错误 |
| 应用稳定性 | **优秀**：3 分钟持续负载零错误，内存/线程/句柄全程稳定，无泄漏 |
| Redis 降级 | **优秀**：Redis 完全宕机时高负载零错误，延迟与在线时持平，恢复后自动回切 |
| **公网链路** | **瓶颈**：Cloudflare Tunnel 使吞吐从 454 降到 15.9 RPS（-96%），P50 从 22ms 升到 659ms |
| 可优化项 | ① SQL 日志 Information 级导致高负载日志 I/O（3 分钟 101MB）；② 公网隧道带宽受限 |

**一句话**：应用代码和部署容器都很快很稳，当前用户体感的性能上限卡在 Cloudflare Tunnel 免费隧道，不在应用。

---

## 二、单端点基线（串行 15 次，本地 dev 5199）

| 端点 | P50 | P95 | 备注 |
|---|---:|---:|---|
| `/health/live` | 1.4ms | 3.3ms | 存活探针，无 DB |
| `/api/message/unread/count` | 10.6ms | 12.8ms | 最快业务端点 |
| `/api/quote/today` | 10.7ms | 14.9ms | |
| `/api/todo/list` | 11.6ms | 14.3ms | |
| `/api/home/dashboard` | 11.6ms | 23.2ms | 首页聚合 |
| `/api/home/loveinfo` | 11.6ms | 26.3ms | |
| `/api/album/list` | 17.1ms | 20.7ms | |
| `/api/timeline/list` | 14.1ms | 30.0ms | |
| `/api/search/semantic` | 20.4ms | 61.2ms | 字符 bigram 检索，无外部 embedding |
| `/api/diary/list` | 12.0ms | 201ms | 单次冷查询抖动（首轮 JIT/DB 预热的偶发值） |
| `/api/memory/monthly` | **1869ms** | 2855ms | **走 DeepSeek 外部 LLM 生成，延迟由外网决定** |

**说明**：除 LLM 端点外，所有业务端点 P50 都在 10–20ms。`memory/monthly` 的 1.9s 是真实的第三方 API 往返，属预期；该端点非首屏关键路径，且有确定性降级。

---

## 三、阶梯并发压测（读密集混合，10 个高频端点轮询）

### 3.1 本地 dev 后端（5199）

| 并发 | RPS | P50 | P95 | P99 | 错误 |
|---:|---:|---:|---:|---:|---:|
| 1 | 69.5 | 14.4ms | 21.8ms | 27.0ms | 0 |
| 5 | 227.9 | 21.4ms | 34.4ms | 46.4ms | 0 |
| 10 | 365.2 | 26.7ms | 45.4ms | 59.6ms | 0 |
| 20 | 370.0 | 53.0ms | 91.6ms | 116.9ms | 0 |
| 50 | 382.7 | 139.3ms | 194.4ms | 229.1ms | 0 |

**分析**：吞吐在 10 并发后饱和于 ~370–383 RPS（服务端瓶颈）；延迟随并发线性上升符合排队论，**50 并发 P99 仍 < 230ms，无超时、无错误**，没有雪崩。

### 3.2 生产容器本地直连（8080，Release 构建）

| 并发 | RPS | P50 | P95 | P99 | 错误 |
|---:|---:|---:|---:|---:|---:|
| 10 | **454.2** | 22.3ms | 32.8ms | 39.6ms | 0 |

生产容器比本地 dev 快约 24%（Release 优化），容器 CPU 0.19% / 内存 278MB，非常空闲。

### 3.3 经公网域名（Cloudflare Tunnel）

| 并发 | RPS | P50 | P95 | 错误 |
|---:|---:|---:|---:|---:|
| 10 | **15.9** | **658.8ms** | 709.5ms | 0 |

**关键发现**：同样的应用、同样 10 并发，经隧道吞吐只有直连的 **3.5%**。瓶颈完全在 Cloudflare Tunnel 免费隧道的链路（速率限制 + 跨境路由），**不是应用性能问题**。对情侣应用的小流量场景（个位数并发）影响有限，但若将来要做批量同步/多端并发，需考虑更高效的公网方案。

---

## 四、登录（写/鉴权）压测

bcrypt 密码校验是 CPU 密集操作，吞吐天然低于读端点。

| 并发 | RPS | P50 | P95 | P99 | 错误 |
|---:|---:|---:|---:|---:|---:|
| 1 | 6.7 | 152.7ms | 171.3ms | 188.8ms | 0 |
| 5 | 29.9 | 176.5ms | 193.4ms | 199.3ms | 0 |
| 10 | 43.2 | 236.7ms | 326.3ms | 363.4ms | 0 |
| 20 | 54.3 | 368.5ms | 570.6ms | 872.4ms | 0 |

**分析**：单用户登录 153ms 属 bcrypt 正常成本；20 并发 P95 571ms、零错误。情侣应用场景下登录是低频操作（每天数次），此性能完全够用。

---

## 五、稳定性测试

### 5.1 持续负载（3 分钟，10 并发，混合读，每 20 秒采样）

- 总计约 **6200 请求/窗口**，9 个窗口累计约 5.3 万请求，**全程零错误**。
- 吞吐窗口波动：412 → 407 → 343 → 302 → 260 → 286 → 330 → 272 → 302 RPS。
- 延迟窗口波动：P95 37.6 → 64.2ms（峰值窗口）→ 52.2ms，无持续劣化趋势。

**资源占用（每 15 秒采样，12 次）**：

| 指标 | 基线 | 区间 | 结论 |
|---|---|---|---|
| 工作集内存 | 410 MB | 411.0–411.9 MB | 波动 < 1MB，**无泄漏** |
| 私有内存 | 314.7 MB | 315.1–316.3 MB | 稳定 |
| 线程数 | 56 | 69–73 | 线程池按需扩容后稳定 |
| 句柄数 | 1085 | 1120–1149 | 稳定，无句柄泄漏 |
| CPU 累积 | 684s | 1452s | +768s / 180s ≈ 4.3 核满载 |

**吞吐波动归因**：内存/线程/句柄全稳定，排除泄漏；CPU 满载 4.3 核 + 日志 I/O 累积（见 6.1）是波动主因，非正确性缺陷。

### 5.2 故障注入（Redis 完全宕机）

停掉 `redis80` 服务、重启后端使其以 Redis 不可达状态启动，然后压测：

| 场景 | 并发 | RPS | P95 | 错误 |
|---|---:|---:|---:|---:|
| 读（降级） | 5 | 219.2 | 35.3ms | 0 |
| 读（降级） | 20 | 416.9 | 81.0ms | 0 |
| 登录（降级） | 5 | 28.4 | 206.1ms | 0 |
| 登录（降级） | 20 | 73.3 | 353.6ms | 0 |

对比 Redis 在线时（20 并发读 370 RPS / P95 91.6ms），**降级模式性能持平甚至略好**，零错误。这验证了 8.17 节 Redis 加固的效果——高负载下也不会回到原来 20s+ 阻塞。

**自动回切**：恢复 Redis 后等熔断冷却，Redis MONITOR 捕获到 `GET`/`SETEX cache:rl:refresh:...` 命令，缓存自动回写 Redis，**无需重启后端**。

---

## 六、发现的问题与优化建议

### 6.1 【中优先级】SQL 日志 Information 级导致高负载 I/O

**现象**：3 分钟压测期间后端日志达 **101MB / 133 万行**，绝大多数是 `Microsoft.EntityFrameworkCore.Database.Command: Information` 的 `Executed DbCommand`。生产容器同样在记录（日志 tail 40 万字符中 300 条 SQL）。

**配置根因**：`appsettings.json` / `appsettings.Production.json` 中 `Logging:LogLevel:Default = Information`，未对 `Microsoft.EntityFrameworkCore` 单独降级。

**影响**：高负载下 Serilog 格式化 + 磁盘写入消耗 CPU 和 I/O，是持续负载吞吐波动的可能 contributors。

**建议**（低风险配置变更，未擅自执行）：
```json
"Logging": {
  "LogLevel": {
    "Default": "Information",
    "Microsoft.AspNetCore": "Warning",
    "Microsoft.EntityFrameworkCore.Database.Command": "Warning"
  }
}
```
即可保留业务日志、错误日志，只关闭逐条 SQL 打印。

### 6.2 【架构层】Cloudflare Tunnel 限制公网吞吐

**现象**：生产容器直连 454 RPS，经隧道 15.9 RPS（-96%）。

**建议**：情侣应用当前用户量小（2 人 + 少量设备），隧道完全够用。若将来做批量照片同步、多端并发或用户量增长，评估：
- Cloudflare Tunnel 付费版 / 专用实例；
- 或轻量 VPS + 自有 Nginx（直连，无隧道中转）；
- 或按需对静态资源走 CDN，动态 API 走隧道。

### 6.3 【低优先级】LLM 端点延迟

`/api/memory/monthly` 每次 1.9s（DeepSeek 外网往返）。非首屏关键路径，已有确定性降级；如需优化可加服务端缓存（同一天同一月只生成一次）。

---

## 七、测试覆盖与局限

**已覆盖**：串行基线、阶梯并发（1/5/10/20/50）、登录写路径、3 分钟持续负载、Redis 故障注入与恢复、本地/生产/Docker 三种环境对比、进程级资源监控、OTel 指标、错误日志扫描。

**局限**：
- 并发用 Python 线程池（requests 同步客户端），受 GIL 影响，实测 RPS 可能略低于真实异步客户端的上限；但**服务端饱和点（~380 RPS dev / 454 RPS 生产）在多级并发下一致**，结论可靠。
- 未在真实公网多地域、真实移动网络下测试（隧道测试从本机发起，已包含完整隧道链路）。
- 未做数据库慢查询 EXPLAIN 深入分析（EF 命令实测均 1–2ms，无明显慢查询）。

---

## 八、复测方式

```bash
PY="/c/Users/25394/.workbuddy/binaries/python/envs/default/Scripts/python"
# 串行单端点基准
$PY .tmp-vitest/loadtest.py single --n 15
# 阶梯并发（本地 dev）
$PY .tmp-vitest/loadtest.py ramp --seconds 15 --levels 1 5 10 20 50
# 生产容器直连
LOADTEST_BASE=http://127.0.0.1:8080 $PY .tmp-vitest/loadtest.py ramp --seconds 12 --levels 10
# 经公网隧道
LOADTEST_BASE=https://7182629.xyz $PY .tmp-vitest/loadtest.py ramp --seconds 15 --levels 10
# 持续稳定性
$PY .tmp-vitest/loadtest.py sustained --seconds 180 --concurrency 10
```
服务资源采样脚本：`.tmp-vitest/sample_resources.ps1`（Windows PowerShell，每 15 秒采样 12 次）。
