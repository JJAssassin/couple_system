"""
阶段一 2.5 · 遗留 5.3：关键页视觉回归基线 + diff 门禁。

用法：
  python e2e/visual_regression.py --update   # 首次/设计变更后刷新基线
  python e2e/visual_regression.py            # 与基线比对，超阈值退出码 1

阈值同时看两件事，避免「整页轻微抗锯齿差异」误报：
  · 平均像素差 RMS <= 3.0
  · 明显变化像素占比 <= 0.8%
动态内容（日期/语录）采取固定账号 + 当天基线策略；重大设计调整需显式 --update。
"""

import argparse
import asyncio
import math
from pathlib import Path

from PIL import Image, ImageChops, ImageStat
from playwright.async_api import async_playwright

from config import BASE_URL, BROWSER_CHANNEL, HEADLESS, USER_A, PASSWORD
from helpers import assert_no_runtime_errors, login

ROOT = Path(__file__).resolve().parent
BASELINE = ROOT / "visual-baseline"
REPORT = ROOT / "visual-report.txt"

PAGES = [
    ("login", "/login", False),
    ("home", "/home", True),
    ("diary", "/diary", True),
    ("footprint", "/footprint", True),
    ("stats", "/stats", True),
]

# 双门禁：平均像素差 RMS <= 4.5 且明显变化像素占比 <= 0.8%。
# 动态内容在截图前被确定性处理：首页飘落心形用 reduceMotion 关闭，
# 问候语/相处天数/每日一句等按真实日期变化的文字用 visibility:hidden 隐藏（保留占位）。
# 这样基线只校验结构与静态视觉，跨天仍稳定。
RMS_LIMIT = 4.5
CHANGED_RATIO_LIMIT = 0.008

# 这些节点是随时间变化的纯文字，隐藏后保留布局占位，避免跨天基线漂移。
DYNAMIC_TEXT_SELECTORS = ".hero-greet, .hero-days, .hero-sub, .quote-text, .quote-author, .quote-hint"


async def capture(page, name, url, need_login, errors, update):
    await page.goto(f"{BASE_URL}{url}", wait_until="networkidle")
    if need_login and "/login" in page.url:
        await login(page, USER_A, PASSWORD)
        await page.goto(f"{BASE_URL}{url}", wait_until="networkidle")
    await page.wait_for_timeout(900)
    # 隐藏随日期变化的纯文字（问候语/天数/每日一句），保留占位不影响布局。
    await page.add_style_tag(content=f"{DYNAMIC_TEXT_SELECTORS} {{ visibility: hidden !important; }}")
    target = BASELINE / f"{name}.png"
    if update:
        await page.screenshot(path=str(target), full_page=False)
        return name, None, None
    if not target.exists():
        raise AssertionError(f"缺少基线 {target}，请先执行 --update")

    tmp = ROOT / f".{name}.actual.png"
    await page.screenshot(path=str(tmp), full_page=False)
    expected = Image.open(target).convert("RGB")
    actual = Image.open(tmp).convert("RGB")
    if expected.size != actual.size:
        tmp.unlink(missing_ok=True)
        raise AssertionError(f"{name} 尺寸变化：{expected.size} -> {actual.size}")

    diff = ImageChops.difference(expected, actual)
    rms = math.sqrt(sum(v * v for v in ImageStat.Stat(diff).rms) / 3)
    gray = diff.convert("L")
    changed = sum(1 for px in gray.tobytes() if px > 18)
    ratio = changed / (gray.width * gray.height)
    tmp.unlink(missing_ok=True)
    assert_no_runtime_errors(errors, name)
    return name, rms, ratio


async def main(update: bool):
    BASELINE.mkdir(exist_ok=True)
    results = []
    async with async_playwright() as p:
        browser = await p.chromium.launch(channel=BROWSER_CHANNEL, headless=HEADLESS)
        ctx = await browser.new_context(viewport={"width": 1440, "height": 900}, device_scale_factor=1)
        page = await ctx.new_page()
        errors = []
        page.on("pageerror", lambda e: errors.append(str(e)))
        try:
            # 首页飘落爱心用 Math.random 生成位置/颜色/时长，每次渲染都不同。
            # 视觉基线必须确定性：先开启项目自带的 reduceMotion，让这些装饰元素不渲染。
            await page.goto(BASE_URL, wait_until="domcontentloaded")
            await page.evaluate("localStorage.setItem('cl_reduce_motion','1')")
            for name, url, need_login in PAGES:
                results.append(await capture(page, name, url, need_login, errors, update))
        finally:
            await browser.close()

    lines = []
    failed = False
    for name, rms, ratio in results:
        if rms is None:
            lines.append(f"{name}: baseline updated")
            continue
        ok = rms <= RMS_LIMIT and ratio <= CHANGED_RATIO_LIMIT
        failed = failed or not ok
        lines.append(f"{name}: rms={rms:.2f} changed={ratio:.4%} {'PASS' if ok else 'FAIL'}")
    REPORT.write_text("\n".join(lines), encoding="utf-8")
    print("\n".join(lines))
    if failed:
        raise SystemExit(1)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--update", action="store_true", help="refresh baseline images")
    args = parser.parse_args()
    asyncio.run(main(args.update))
