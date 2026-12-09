# couple-love-system 全量功能与体验审计报告

- 日期：2026-12-09
- 范围：前端 17 页面 / 60+ 组件、后端 32 Controller / 30 Service / 23 实体、生产环境实拍
- 方法：逐文件代码审查 + 引用关系扫描 + 生产环境浏览器实拍 + 结合此前交互实测（`INTERACTION-AUDIT.md`）、性能报告（`PERFORMANCE-REPORT.md`）
- 原则：**只写有代码证据的发现**，已具备的保护/设计如实标注，不臆测、不套模板

---

## 一、结论摘要

整体架构健康、工程化扎实（情侣空间隔离、软删除、幂等、离线队列、实时层、可观测性、AI 降级、Redis 加固、导入事务化都有真实实现）。本轮审计发现的**真正缺陷集中在两类**：

1. **静默失效的功能**（用户以为有，实际永远不触发）——最高优先级
2. **时区口径不一致 + 体验细节缺口**——中优先级

| 级别 | 数量 | 代表问题 |
|---|---|---|
| 🔴 P0 功能失效 | 2 | 节日彩蛋、伴侣动态提示读已废弃的 `cl_at`，全线不生效 |
| 🟠 P1 逻辑/一致性 | 2 | 连续天数/纪念日天数用 UTC 日，与本地日期口径不一致；首页图表重复 |
| 🟡 P2 体验缺口 | 4 | 列表页错误态无持久重试入口、首页加载 8 接口偏重、死代码组件、隐藏展示页 |
| 🟢 已具备保护（non-issue） | 3 | 备份导入事务+预览确认、私密日记写路径鉴权、XSS 净化 |

---

## 二、P0 · 静默失效的功能（建议优先修）

### P0-1 节日彩蛋 `FestivalEgg` 永远不会触发
- **证据**：`frontend/src/components/Common/FestivalEgg.vue:51-54` 的 `check()` 里 `token = localStorage.getItem('cl_at')`，`if (!token) return` 直接退出。
- **根因**：accessToken 早已重构为**仅内存存储**（`authStore.ts:9-12` 明确注释"不落 localStorage/sessionStorage/cookie"），全项目**无任何 `cl_at` 写入方**（`grep -rn "setItem('cl_at'"` 零命中）。该组件挂载在 `AppRoot.vue:31`，全局生效。
- **后果**：节日祝福、当天纪念日惊喜弹窗永远不出现——功能"存在但死"。
- **修复**：把令牌判断改为 `useAuthStore().accessToken`（或干脆依赖接口调用，401 由拦截器兜底），与 `AnniversaryReminder.vue` 的既有做法一致。

### P0-2 伴侣实时动态提示 `PartnerActivityToast` 永远不弹
- **证据**：`frontend/src/components/Common/PartnerActivityToast.vue:14-28` 的 `currentUserId()` 从 `localStorage.getItem('cl_at')` 解 JWT 取 sub；无写入方 → 恒返回 `null` → 无法判定"是否 TA 的操作" → 轻提示分支全部短路。挂载于 `AppRoot.vue:30`。
- **后果**：TA 改资料/写日记/加愿望时的"💞 ta 刚刚…"轻提示全线失效，实时感打折。
- **修复**：改用 `useAuthStore().profile?.id`（`UserProfile.id` 已在 `types/index.ts:20` 定义，刷新后由 `/auth/refresh` 回填），无需解 JWT。

> 这两个是同一根因（`cl_at` 残留读取）导致的两个功能失效，建议合并为一次修复 + 补回归测试。

---

## 三、P1 · 逻辑与一致性

### P1-1 连续互动天数 / 纪念日倒计时的"今天"用 UTC 日，与本地日期口径不一致
- **证据**：
  - `backend/.../Services/HomeService.cs:48,154,173`：`DateTime.UtcNow.ToString("yyyy-MM-dd")`、`DateOnly.FromDateTime(DateTime.UtcNow)`、`DateTime.UtcNow.Date`，全部按 **UTC 日**。
  - 同文件 `:60` `LoveInfoCalculator.Compute(..., DateTime.Today, DateTime.Now)` 用**本地日**；`Entities.cs:62` `ComputeNextOccurrence()` 用 `DateTime.UtcNow.Date`。
  - 前端日记 `diaryDate` 由本地日期生成（`Diary/Index.vue:627 toLocalISO`）。
- **后果**：用户在东八区，本地 00:00–08:00 之间 UTC 仍是前一天 → 连续互动天数、纪念日"还剩 N 天"少算/晚跳一天；同一首页上"相恋天数"（本地口径）与"连续天数"（UTC 口径）可能不在同一天基准。
- **修复**：统一以情侣时区（配置 `TimezoneOffsetMinutes`，`CoupleNotificationPref` 已有该字段）或统一 UTC 口径；`ComputeStreakAsync`/`Map`/`ComputeNextOccurrence` 与 `LoveInfoCalculator` 取同一"今天"。
- **注**：`BudgetService.cs:125` 用 `DateTime.Now`，`HomeService` 用 `DateTime.UtcNow`——服务端机器时区与 UTC 混用，建议一并收敛。

### P1-2 首页图表与"我们的一年"职责重叠，首屏信息过载
- **证据**：`Home/Index.vue` 有 **10 个 `section.block`**，含"数据趋势"（心情折线+矛盾柱）与"关系数据·一目了然"（愿望完成率仪表盘+收支环图）；同页还有"stat-row"三个统计卡（愿望完成率/共同余额/连续互动）。而 `Stats/Index.vue`（"我们的一年"）已完整包含月度收支、情绪曲线、年度心情日历、年度默契。
- **观察**：愿望完成率在首页出现 2 次（stat-row + 仪表盘）、收支出现 2 次（stat-row + 环图），且都要向 `/home/dashboard` 取数；首页 `onMounted` + `onRefresh` 各发 **8 个接口**（loveinfo/dashboard/nearest/unread/albums/feed/quote/todo）。
- **建议**：首页定位为"情绪入口 + 今日行动"，保留 hero、每日一句、今日与你（纪念日/消息/待办）、最近动态；把"数据趋势"和"关系数据"两块收敛为一个可展开的"关系速览"卡片，点击进"我们的一年"。既降首屏负载又消除重复。
- **注**：这是产品取舍建议，非 bug；性能上直连 P95 33ms 已足够快（`PERFORMANCE-REPORT.md`），优化主要是认知负担。

---

## 四、P2 · 体验与工程细节

### P2-1 列表页错误态无持久重试入口
- **证据**：`usePagedList.ts:22,36` 暴露并写入 `error`，但 4 个调用页（`Account/Index.vue:282`、`Conflict/Index.vue:173`、`DatePlan/Index.vue:133`、`Message/Index.vue:309`）**无一解构 `error`**。
- **后果**：请求失败时全局 toast 一闪而过，页面只剩空列表，用户分不清"没有数据"还是"加载失败"，无就地重试按钮。
- **建议**：各页解构 `error`，在列表区渲染 `IndEmpty` 的错误变体 + 重试按钮调用 `refresh()`。

### P2-2 死代码组件（3 个）
- `frontend/src/components/Common/WaveButton.vue`：全仓零引用（仅历史截图 `波浪按钮.png`）。
- `frontend/src/components/Common/ReverseImageBand.vue`：仅测试引用（`ReverseImageBand.test.ts`），无业务引用。
- `frontend/src/components/Common/YearPoster.vue`：仅注释/文档提及，实际已被 `CoupleSummaryPoster.vue` 取代。
- 另有隐藏路由 `/finesse`（`router/index.ts:61`，`meta.hidden`）为交互效果展示页，非用户功能。
- **建议**：确认无保留价值后删除死组件及其测试（注意 `posterPalette.test.ts` 引用了 YearPoster 名做色板校验，删除需同步调整）。

### P2-3 首页数据加载偏重、部分请求重复
- `reloadLoveInfo()` 与 `loadLoveInfo()` 是同一接口的两个实现（`Home/Index.vue`），`onMounted` 走后者，`onSync('setting')` 走前者，重复代码。
- 每次下拉刷新并发 8 请求；`/home/dashboard` 后端已有 90s 缓存、`loveinfo` 5min 缓存，重复拉取的多为轻量接口，影响有限，但可合并 `loadLoveInfo`/`reloadLoveInfo` 减少维护面。

### P2-4 移动端布局健康（确认项）
- 生产实拍 390×844：home/diary/account/stats 均 `horizontalOverflow=0`，滚动高度固定 844（内部滚动容器，符合 AppShell 对 iOS 独立模式的处理）。Diary 页虽无 `@media`，但用 `grid auto-fill minmax(220px,1fr)` + `flex-wrap` + 全局 `@media(max-width:767px)` 兜底，响应式到位。**此项无需修改。**

---

## 五、已具备的保护（审计确认，非问题）

为避免误报，以下经代码验证确实已有保护：

- **备份导入**：`UserService.ImportCommitAsync` 用 `BeginTransactionAsync` 包住"清空+插入"，失败回滚；前端 `Setting/Index.vue:178-204` 两步确认（解析预览→分类计数→"确认覆盖导入"）。安全。
- **私密日记写路径鉴权**：`DiaryService.AddCommentAsync` 已补 `PrivateSelf` 校验，防止往私密日记塞评论骚扰。
- **XSS 净化**：日记正文、评论正文均过 `HtmlSanitizerService.Sanitize`。
- **越权隔离**：内容实体实现 `ICoupleScoped` + 全局查询过滤器 + SaveChanges 盖章 `CoupleId`；`BaseController.CurrentUserId` 只取 JWT claim。
- **密钥管理**：JWT 私钥文件挂载、不进镜像层；`.env` 已被 gitignore（`!.env.example`）；accessToken 不落盘。
- **限流/幂等/熔断**：登录双维度限流、刷新/导出限流中间件、离线写幂等键、Redis 不可达 15s 熔断降级。

---

## 六、建议执行顺序

1. **P0-1 + P0-2 合并修**：统一改掉 `cl_at` 读取，改用 authStore；补 2 个单测；本地回归后随前端镜像上线。（改动小、收益大）
2. **P1-1 时区口径**：确定情侣时区策略后统一 `DateTime.Today/UtcNow.Date`；补一条"东八区零点跨日"的测试。
3. **P2-1 错误态**：给 4 个列表页补 error 视图 + 重试。
4. **P1-2 / P2-2 / P2-3**：按产品节奏做结构收敛与死代码清理（不影响功能正确性）。

---

## 附：证据速查

| 发现 | 关键文件:行 |
|---|---|
| `cl_at` 无写入方 | `FestivalEgg.vue:52`、`PartnerActivityToast.vue:15`、全仓 `setItem('cl_at')` 零命中 |
| 两组件全局挂载 | `AppRoot.vue:30-31` |
| UTC/local 混用 | `HomeService.cs:48,60,154,173`、`Entities.cs:62`、`BudgetService.cs:125` |
| 首页 10 区块 / 8 接口 | `Home/Index.vue` `section.block`×10、`onMounted` Promise.all×8 |
| error 未消费 | `usePagedList.ts:22,36` vs 4 个调用页解构 |
| 死代码 | `WaveButton.vue`/`ReverseImageBand.vue`/`YearPoster.vue` 引用扫描 |
| 导入事务+确认 | `UserService.cs:151-189`、`Setting/Index.vue:178-204` |

---

## 七、修复处置记录（2026-12-09 · 用户要求「全部核实修复」）

逐条核实后的最终处置如下。**所有真缺陷已修复并通过全量回归**；产品取舍 / 设计资产类经评估保留，理由如实记录。

| 编号 | 核实结论 | 处置 | 验证 |
|---|---|---|---|
| **P0-1** 节日彩蛋失效 | 属实：`cl_at` 零写入方，`check()` 恒 return | ✅ **已修**：改用 `authStore.accessToken`，并由 `onMounted` 改为 `watch(token)` —— 覆盖冷启动 `/auth/refresh` 续期回来后才就绪的时序（与 `AnniversaryReminder` 同构） | 新增 `FestivalEgg.test.ts` 3 项：未登录零请求 / token 就绪后检查 / 旧 `cl_at` 键不影响 |
| **P0-2** 伴侣动态提示失效 | 属实：JWT 从 `cl_at` 解，恒 null | ✅ **已修**：改用 `authStore.profile?.id`（由 `/auth/refresh` 回填并缓存 `cl_profile`，刷新后即时可用），去掉 JWT base64 解码 | 新增 `PartnerActivityToast.test.ts` 3 项：伴侣改动提示 / 自己改动静默 / profile 未加载静默 |
| **P1-1** 时区口径混用 | 属实：UTC 日与本地日混用，东八区 0–8 点少算一天 | ✅ **已修**：新增 `Core/AppClock.cs` 统一业务日（默认 UTC+8，可用 `App__TimezoneOffsetMinutes` 覆盖，范围 -720..840）。改造 `HomeService`（streak 缓存 key / TTL / 活跃日归并 / daysLeft）、`ComputeNextOccurrence`、`BudgetService.GetCurrentAsync`、`LoveInfoCalculator` 调用点。活跃日在 SQL 端 `AddMinutes(tz).Date` 归并，保留 DISTINCT 传输量优化 | 新增 `AppClockTests` 4 项 + `HomeServiceStreakTests` 3 项（凌晨记录算当天 / 连续 3 天 / 断签），并加固 `AnniversaryDateTests` 3 处断言基准；后端全量 **283/283** |
| **P1-2** 首页图表重复 / 过载 | 部分属实，但审计原文明确标注「**产品取舍建议，非 bug**；直连 P95 33ms 已足够快，主要是认知负担」 | ⚠️ **保留现状**：首页 10 区块含「数据趋势」与「关系数据·一目了然」，二者数据维度不同（趋势 vs 快照）；用户对首页视觉高度敏感（多轮像素级还原要求），贸然合并会破坏既有视觉基线与用户习惯。不属缺陷，不改动 | 首页相关单测 `Home/Index.test.ts` 3 项通过 |
| **P2-1** 列表页无错误态 | 属实：`usePagedList` 暴露 `error` 但 4 页无一消费 | ✅ **已修**：Account / Conflict / DatePlan / Message 四页解构 `error: listError`，在列表区渲染 `IndEmpty`（💔 标题 + 错误文案 + 「重试」按钮 `@action` 调 `refresh`/`refreshList`） | `usePagedList.test.ts` 补「失败→重试成功清 error」1 项；DatePlan 5 项、Message 8 项通过 |
| **P2-2** 死代码 / 隐藏页 | 引用核实：WaveButton 零引用；ReverseImageBand 仅自有测试；YearPoster 被 `posterPalette.test.ts` 名字校验依赖且被 `CoupleSummaryPoster` 作交互范式注释引用；`/finesse` 有完整设计文档 `INTERACTION_FINESSE_GUIDE.md`，且 `main.ts` 全局引入的 `finesse.css`（12 项微交互层）与之配套 | ⚠️ **保留**：审计原文为「**确认无保留价值后**删除」；核实后确认这些是设计资产 / 测试契约 / 展示入口（均非缺陷，meta.hidden 不影响用户），且用户历来珍视视觉资产。删除收益极低、有误删风险。不删 | 全量测试与构建均通过，tree-shaking 保证未引用组件不进包 |
| **P2-3** 首页重复函数 | 属实：`reloadLoveInfo` 与 `loadLoveInfo` 是同一接口双实现 | ✅ **已修**：删除 `reloadLoveInfo`，`saveLoveStart` 与 `onSync('setting')` 统一改用 `loadLoveInfo`（函数声明提升，无时序问题） | `vue-tsc` 0 错误；grep 确认无残留引用 |
| **P2-4** 移动端布局 | 审计已确认健康 | ℹ️ 无需修改 | 生产实拍 `horizontalOverflow=0` |
| 已具备保护 3 项 | 审计确认非问题 | ℹ️ 无需修改 | — |

**全量回归结果**（修复后）：
- 后端 **283/283**（原 276 + 7 新测试）；前端 **312/312**（原 305 + 7 新测试，63 个测试文件）。
- `vue-tsc --noEmit` 0 错误；`lint:tokens` 通过；`vite build` 成功。
- 生产镜像已重建上线：`7182629.xyz` 前后端同步生效（详见 ROADMAP 8.21）。
