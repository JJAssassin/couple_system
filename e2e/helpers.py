"""
E2E 公共辅助：登录、错误收集、断言包装。

关键：原巡检脚本用 print 报告失败但不抛异常 —— 作为测试毫无意义。
这里所有断言都真正 fail，CI 才能拦住回归。
"""

import asyncio
from contextlib import asynccontextmanager
from playwright.async_api import async_playwright

from config import BASE_URL, BROWSER_CHANNEL, HEADLESS, USER_A, PASSWORD


class E2EError(AssertionError):
    pass


@asynccontextmanager
async def browser_session(viewport=None):
    """统一创建浏览器/上下文，自动收集 pageerror 与 console error。"""
    async with async_playwright() as p:
        browser = await p.chromium.launch(channel=BROWSER_CHANNEL, headless=HEADLESS)
        ctx = await browser.new_context(
            viewport=viewport or {"width": 1440, "height": 900},
            device_scale_factor=1,
        )
        errors = []
        page = await ctx.new_page()
        page.on("pageerror", lambda e: errors.append(f"PAGEERROR {page.url}: {e}"))

        def on_console(m):
            if m.type != "error":
                return
            text = m.text
            # 登录页的 401 是**设计内行为**：authGuard/ensureSession 冷启动时会试探
            # /api/auth/refresh，未登录返回 401 后走登录流程。这是会话探测，不是故障。
            # 原巡检脚本把这类 console error 全算失败，会产生 4 个假阳性。
            if "/login" in page.url and "401 (Unauthorized)" in text:
                return
            errors.append(f"CONSOLE {m.type} {page.url}: {text}")

        page.on("console", on_console)

        try:
            yield browser, ctx, page, errors
        finally:
            await browser.close()


async def login(page, username=USER_A, password=PASSWORD):
    """登录并等待进入 home。表单有默认值，这里显式填写以防种子变化。"""
    await page.goto(f"{BASE_URL}/login", wait_until="networkidle")

    # 用户名/密码输入框（登录页 id 固定，比 label 定位稳定）
    user_input = page.locator("#login-user")
    pass_input = page.locator("#login-pass")
    if await user_input.count():
        await user_input.fill(username)
    if await pass_input.count():
        await pass_input.fill(password)

    await page.click("button[type=submit]")
    await page.wait_for_url("**/home", timeout=20000)

    # 跳过引导：直接注入标记比点按钮可靠（点击可能受动画/遮挡影响）
    await page.evaluate("localStorage.setItem('cl_onboarded','1')")
    # 关闭节日彩蛋弹窗：CI 全新库的种子纪念日可能命中当天，彩蛋浮层会遮挡
    # 「写日记」等主操作按钮导致 click 超时。与引导标记同理，直接注入当天已读标记，
    # 模拟用户已关闭（生产用户行为不受影响，仅测试环境预设）。
    # 注意：FestivalEgg.vue 的 dayKey 是 `${年}-${MM}${DD}`（月日连写，无中间连字符），
    # 例如 2026-12-10 对应 cl_egg_2026-1210。此前多写了一个连字符导致预设无效、
    # 彩蛋照常弹出，5 项 click 超时。此处必须与组件实现保持逐字符一致。
    await page.evaluate("""() => {
      const pad = n => String(n).padStart(2, '0');
      const d = new Date();
      const key = 'cl_egg_' + d.getFullYear() + '-' + pad(d.getMonth() + 1) + pad(d.getDate());
      localStorage.setItem(key, '1');
    }""")
    # SignalR 长连接会让 networkidle 偶发永远等不到；这里只等 DOM 就绪，
    # 再由显式延时保证 SPA 渲染完成，避免把「连接保活」误判成「页面没加载完」。
    await page.reload(wait_until="domcontentloaded")
    await page.wait_for_timeout(1200)
    # 兜底：若彩蛋仍因时序/时区差异弹出，主动关闭，避免浮层遮挡后续主操作。
    # 这是测试环境防御，不改变产品行为。
    egg_btn = page.locator(".egg-btn")
    if await egg_btn.count():
        await egg_btn.first.click()


async def dom_snapshot(page):
    """失败时的页面快照：URL + 可见按钮 + 正文摘要，用于区分登录态/骨架屏/白屏。"""
    try:
        return await page.evaluate("""() => ({
          url: location.href,
          buttons: Array.from(document.querySelectorAll('button'))
            .map(b => (b.textContent || '').trim()).filter(Boolean).slice(0, 40),
          text: (document.body.innerText || '').slice(0, 600)
        })""")
    except Exception as ex:
        return f"DOM 快照失败: {ex}"


async def click_with_diag(page, locator, label, timeout=15000):
    """带 DOM 诊断的点击：按钮在 timeout 内没渲染出来时输出页面快照，
    避免只剩一句 `waiting for locator...` 无从判断是登录失效、骨架屏还是白屏。"""
    try:
        await locator.wait_for(state="visible", timeout=timeout)
    except Exception:
        raise E2EError(f"{label} 未渲染，DOM 诊断: {await dom_snapshot(page)}")
    await locator.click()


async def click_switch_button(page, text, label):
    """点击 `.view-switch` 中的指定按钮。

    比 `get_by_role` 稳定：切换按钮是页面内的纯文本 button，role 定位在
    CI Playwright Chromium + 移动端视口下曾出现 30s 找不到（桌面端同款定位 PASS），
    大概率是 loading 骨架屏/渲染时序差异。这里用 CSS 锚定 + 显式等待，
    并在超时时输出 DOM 快照，避免再次只能靠猜。
    """
    loc = page.locator(".view-switch button", has_text=text)
    try:
        await loc.wait_for(state="visible", timeout=15000)
    except Exception:
        diag = await page.evaluate("""() => ({
          url: location.href,
          buttons: Array.from(document.querySelectorAll('button'))
            .map(b => (b.textContent || '').trim()).filter(Boolean),
          text: (document.body.innerText || '').slice(0, 600)
        })""")
        raise E2EError(f"{label} 未渲染，DOM 诊断: {diag}")
    await loc.first.click()


async def assert_no_horizontal_overflow(page, label=""):
    """移动端最容易出现横向溢出 —— 逐页检查。"""
    overflow = await page.evaluate(
        "document.documentElement.scrollWidth - window.innerWidth")
    if overflow > 1:
        raise E2EError(f"{label} 横向溢出 {overflow}px")


def assert_no_runtime_errors(errors, label=""):
    if errors:
        raise E2EError(f"{label} 运行时错误:\n" + "\n".join(errors[:20]))


async def cleanup_e2e_diaries(ctx):
    """删除 E2E 写入的占位日记（标题为固定前缀 + 纯数字时间戳）。

    这些日记每次运行标题都不同，会让日记页的视觉回归基线持续漂移。
    清理失败不应把测试判红，因此这里吞掉异常并交给调用方提示。
    """
    prefixes = ("E2E验证", "离线同步验证", "移动端验证")
    try:
        auth = await ctx.request.post(
            f"{BASE_URL}/api/auth/login",
            data={"userName": USER_A, "password": PASSWORD},
        )
        token = (await auth.json())["data"]["accessToken"]
        headers = {"Authorization": f"Bearer {token}"}
        resp = await ctx.request.get(
            f"{BASE_URL}/api/diary/list?page=1&pageSize=200",
            headers=headers,
        )
        items = (await resp.json())["data"]["items"]
        removed = 0
        for item in items:
            title = item.get("title", "")
            for prefix in prefixes:
                suffix = title[len(prefix):] if title.startswith(prefix) else ""
                if suffix.isdigit():
                    await ctx.request.delete(
                        f"{BASE_URL}/api/diary/delete",
                        params={"id": item["id"]},
                        headers=headers,
                    )
                    removed += 1
                    break
        return removed
    except Exception:
        return 0

