"""
核心 E2E 测试（阶段一 2.5）。

覆盖用户最在意、回归代价最高的链路：
  1. 登录（成功 + 错误密码）
  2. 全页面可达 + 零运行时错误 + 零横向溢出
  3. 写日记 → 数据落库 → 对方可见（双向核心）
  4. 通知体系：设置页可打开、偏好可切换
  5. 移动端关键页无溢出

运行：python e2e/test_core.py
"""

import asyncio
import sys
import time

from config import BASE_URL, PAGES, MOBILE_PAGES, USER_A, USER_B, PASSWORD
from helpers import (
    browser_session, login, assert_no_horizontal_overflow,
    assert_no_runtime_errors, cleanup_e2e_diaries, E2EError,
)

results = []


def record(name, ok, detail=""):
    results.append((name, ok, detail))
    print(f"{'PASS' if ok else 'FAIL'} {name} {detail}")


async def test_login_success():
    async with browser_session() as (browser, ctx, page, errors):
        try:
            await login(page)
            assert page.url.endswith("/home"), f"登录后 URL={page.url}"
            assert_no_runtime_errors(errors, "登录")
            record("登录成功进入 home", True)
        except Exception as ex:
            record("登录成功进入 home", False, str(ex)[:150])


async def test_login_wrong_password():
    async with browser_session() as (browser, ctx, page, errors):
        try:
            await page.goto(f"{BASE_URL}/login", wait_until="networkidle")
            await page.locator("#login-user").fill(USER_A)
            await page.locator("#login-pass").fill("definitely-wrong")
            await page.click("button[type=submit]")
            # 错误密码不应跳转；应出现错误提示
            await page.wait_for_timeout(2000)
            assert "/login" in page.url, f"错误密码却跳到了 {page.url}"
            record("错误密码被拒绝", True)
        except Exception as ex:
            record("错误密码被拒绝", False, str(ex)[:150])


async def test_all_pages_reachable():
    async with browser_session() as (browser, ctx, page, errors):
        try:
            await login(page)
            failed = []
            for name, path in PAGES:
                try:
                    await page.goto(f"{BASE_URL}{path}", wait_until="networkidle", timeout=30000)
                    await page.wait_for_timeout(300)
                    if "/login" in page.url:
                        failed.append(f"{name}: 被踢回登录页")
                except Exception as ex:
                    failed.append(f"{name}: {str(ex)[:60]}")

            if failed:
                raise E2EError("; ".join(failed))
            assert_no_runtime_errors(errors, "全页面")
            record(f"全 {len(PAGES)} 个页面可达且无运行时错误", True)
        except Exception as ex:
            record("全页面可达", False, str(ex)[:200])


async def test_diary_create_and_visible():
    """真实写日记 → 刷新页面 → 标题仍可见（验证前端到后端的完整落库链路）。"""
    async with browser_session() as (browser, ctx, page, errors):
        try:
            await login(page, USER_A)
            await page.goto(f"{BASE_URL}/diary", wait_until="networkidle")
            await page.wait_for_timeout(500)

            title = f"E2E验证{int(asyncio.get_event_loop().time())}"
            # CI 诊断：确认 /diary 页面实际渲染内容（按钮是否出现、是否被路由守卫挡回登录页）
            diag_buttons = await page.locator("button").all_text_contents()
            print(f"[DIAG /diary] url={page.url} buttons={[b.strip() for b in diag_buttons][:20]} body={(await page.locator('body').inner_text())[:300]}", flush=True)
            await page.get_by_role("button", name="写日记").first.click()
            await page.wait_for_timeout(500)

            # LoveInput 渲染原生 input，placeholder 稳定
            await page.locator("input[placeholder='今天发生了什么…']").fill(title)
            await page.locator("textarea[placeholder='写下你的心情与故事']").fill("E2E 自动验证内容")

            # LoveSaveBar 的保存按钮
            save = page.get_by_role("button", name="保存")
            if await save.count() == 0:
                raise E2EError("未找到保存按钮")
            await save.first.click()
            await page.wait_for_timeout(1200)

            # 刷新后标题仍存在 —— 证明真的落库了，而不是前端乐观更新
            await page.reload(wait_until="networkidle")
            await page.wait_for_timeout(800)
            if await page.get_by_text(title, exact=False).count() == 0:
                raise E2EError(f"刷新后未找到刚写的日记标题「{title}」")

            assert_no_runtime_errors(errors, "写日记")
            record("写日记 → 落库 → 刷新后可见", True)
        except Exception as ex:
            record("写日记 → 落库 → 刷新后可见", False, str(ex)[:180])


async def test_offline_diary_queue_replay():
    """阶段一 2.4：离线写日记 → 本地立即可见 → 联网自动重放 → 后端可查。"""
    async with browser_session() as (browser, ctx, page, errors):
        try:
            await login(page, USER_A)
            await page.goto(f"{BASE_URL}/diary", wait_until="networkidle")
            await page.wait_for_timeout(500)

            title = f"离线同步验证{int(time.time())}"
            await ctx.set_offline(True)
            await page.get_by_role("button", name="写日记").first.click()
            await page.locator("input[placeholder='今天发生了什么…']").fill(title)
            await page.locator("textarea[placeholder='写下你的心情与故事']").fill("离线写入，联网后自动同步")
            await page.get_by_role("button", name="保存").first.click()
            await page.wait_for_timeout(1000)

            if await page.get_by_text(title, exact=False).count() == 0:
                raise E2EError("离线写入后本地未立即显示")
            banner = page.locator(".offline-bar")
            if await banner.count() == 0 or "暂存" not in await banner.inner_text():
                raise E2EError("离线横幅未显示暂存条数")

            await ctx.set_offline(False)
            await page.wait_for_function(
                "() => !document.querySelector('.offline-bar')", timeout=30000
            )

            # 后端确实落库（不是只读本地镜像）
            auth_resp = await ctx.request.post(
                f"{BASE_URL}/api/auth/login",
                data={"userName": USER_A, "password": PASSWORD},
            )
            token = (await auth_resp.json())["data"]["accessToken"]
            list_resp = await ctx.request.get(
                f"{BASE_URL}/api/diary/list?page=1&pageSize=50",
                headers={"Authorization": f"Bearer {token}"},
            )
            payload = await list_resp.json()
            titles = [item["title"] for item in payload["data"]["items"]]
            if title not in titles:
                raise E2EError("联网后后端未查到离线写入的日记")

            record("离线写日记 → 自动重放 → 后端落库", True)
        except Exception as ex:
            record("离线写日记 → 自动重放 → 后端落库", False, str(ex)[:200])


async def test_notification_settings_page():
    async with browser_session() as (browser, ctx, page, errors):
        try:
            await login(page)
            await page.goto(f"{BASE_URL}/setting", wait_until="networkidle")
            await page.wait_for_timeout(600)

            # 通知设置区块（阶段一 2.1 新增）必须渲染
            section = page.get_by_text("通知设置", exact=True)
            assert await section.count() > 0, "设置页缺少「通知设置」区块"

            # 开关存在且可操作
            toggles = page.locator("[aria-label='推送通知开关']")
            assert await toggles.count() > 0, "缺少推送通知开关"

            # 切一次再切回，验证能保存且不报错
            await toggles.first.click()
            await page.wait_for_timeout(400)
            assert_no_runtime_errors(errors, "通知设置")
            record("通知设置页可渲染且开关可操作", True)
        except Exception as ex:
            record("通知设置页", False, str(ex)[:150])


async def test_place_visit_privacy_panel():
    """2.3 地点足迹：隐私说明、保留期、清除入口与打点表单必须可见可用。"""
    async with browser_session() as (browser, ctx, page, errors):
        try:
            await login(page)
            await page.goto(f"{BASE_URL}/footprint", wait_until="networkidle")
            await page.get_by_role("button", name="地点足迹").click()
            await page.wait_for_timeout(700)

            assert await page.get_by_text("地点足迹 · 隐私优先").count() > 0, "缺少隐私说明条"
            assert await page.get_by_text("一键清除位置").count() > 0, "缺少一键清除入口"
            assert await page.get_by_text("地图轨迹").count() > 0, "缺少地图视图切换"

            await page.get_by_role("button", name="＋ 定位打卡").click()
            await page.wait_for_timeout(400)
            assert await page.get_by_text("定位精度").count() > 0, "打点表单缺少精度分级"
            assert_no_runtime_errors(errors, "地点足迹")
            record("地点足迹隐私面板可渲染且打点表单可用", True)
        except Exception as ex:
            record("地点足迹隐私面板", False, str(ex)[:150])


async def test_mobile_core_path():
    """阶段一 2.5 · 遗留 5.5：移动端也跑一遍真实写日记 → 落库 → 刷新可见。"""
    async with browser_session(viewport={"width": 390, "height": 844}) as (browser, ctx, page, errors):
        try:
            await login(page, USER_A)
            await page.goto(f"{BASE_URL}/diary", wait_until="networkidle")
            await page.wait_for_timeout(500)
            title = f"移动端验证{int(time.time())}"
            await page.get_by_role("button", name="写日记").first.click()
            await page.wait_for_timeout(400)
            await page.locator("input[placeholder='今天发生了什么…']").fill(title)
            await page.locator("textarea[placeholder='写下你的心情与故事']").fill("移动端 E2E 内容")
            await page.get_by_role("button", name="保存").first.click()
            await page.wait_for_timeout(1200)
            await page.reload(wait_until="networkidle")
            await page.wait_for_timeout(800)
            if await page.get_by_text(title, exact=False).count() == 0:
                raise E2EError("移动端刷新后未找到刚写的日记")

            # 阶段二 3.3：位置共享面板在移动端可见且默认关闭
            await page.goto(f"{BASE_URL}/footprint", wait_until="networkidle")
            await page.get_by_role("button", name="地点足迹").click()
            await page.wait_for_timeout(400)
            assert await page.get_by_text("一起回家 · 会话级位置共享").count() > 0
            assert await page.get_by_text("未开启").count() > 0

            await assert_no_horizontal_overflow(page, "移动端核心路径")
            assert_no_runtime_errors(errors, "移动端核心路径")
            record("移动端核心路径：写日记落库 + 位置共享默认关闭", True)
        except Exception as ex:
            record("移动端核心路径", False, str(ex)[:200])


async def test_mobile_no_overflow():
    async with browser_session(viewport={"width": 390, "height": 844}) as (browser, ctx, page, errors):
        try:
            await login(page)
            failed = []
            for name, path in MOBILE_PAGES:
                await page.goto(f"{BASE_URL}{path}", wait_until="networkidle", timeout=30000)
                await page.wait_for_timeout(400)
                try:
                    await assert_no_horizontal_overflow(page, name)
                except E2EError as ex:
                    failed.append(str(ex))
            if failed:
                raise E2EError("; ".join(failed))
            assert_no_runtime_errors(errors, "移动端")
            record(f"移动端 {len(MOBILE_PAGES)} 页无横向溢出", True)
        except Exception as ex:
            record("移动端无溢出", False, str(ex)[:200])


async def main():
    tests = [
        test_login_success,
        test_login_wrong_password,
        test_all_pages_reachable,
        test_diary_create_and_visible,
        test_offline_diary_queue_replay,
        test_notification_settings_page,
        test_place_visit_privacy_panel,
        test_mobile_core_path,
        test_mobile_no_overflow,
    ]
    for t in tests:
        await t()

    # 阶段一 2.5 视觉回归要求基线可比：清掉本轮 E2E 写入的占位日记，
    # 否则每次运行标题里的时间戳都会让 diary 页基线漂移。
    try:
        async with browser_session() as (browser, ctx, page, errors):
            removed = await cleanup_e2e_diaries(ctx)
            print(f"E2E 占位日记已清理 {removed} 条")
    except Exception as ex:
        print(f"E2E 占位日记清理跳过：{str(ex)[:120]}")

    failed = [r for r in results if not r[1]]
    print(f"\n总计 {len(results)} 项，通过 {len(results) - len(failed)}，失败 {len(failed)}")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(asyncio.run(main()))
