"""
E2E 测试配置（阶段一 2.5）。

设计取向：
  · 用 Python Playwright + 系统 Chrome（channel="chrome"）—— 本机已有，无需下载浏览器。
  · 不侵入前端 npm 依赖树；E2E 独立在 e2e/ 目录。
  · 环境变量覆盖地址，便于 CI / 不同端口部署。
"""

import os

BASE_URL = os.environ.get("E2E_BASE_URL", "http://127.0.0.1:5174")
# 本机有系统 Chrome，用 channel="chrome" 免下载浏览器；
# CI 无系统 Chrome，设 E2E_BROWSER="" 走 playwright install chromium 下载的浏览器。
BROWSER_CHANNEL = os.environ.get("E2E_BROWSER", "chrome") or None
HEADLESS = os.environ.get("E2E_HEADLESS", "1") != "0"

# demo 账号（项目固定种子）
USER_A = "partner_a"
USER_B = "partner_b"
PASSWORD = "123456"

# 所有需登录访问的页面（与前端 router 保持一致）
PAGES = [
    ("home", "/home"),
    ("timeline", "/timeline"),
    ("diary", "/diary"),
    ("wish", "/wish"),
    ("todo", "/todo"),
    ("board", "/board"),
    ("quiz", "/quiz"),
    ("album", "/album"),
    ("message", "/message"),
    ("conflict", "/conflict"),
    ("account", "/account"),
    ("dateplan", "/dateplan"),
    ("footprint", "/footprint"),
    ("anniversary", "/anniversary"),
    ("stats", "/stats"),
    ("setting", "/setting"),
]

MOBILE_PAGES = [
    ("m-home", "/home"),
    ("m-diary", "/diary"),
    ("m-account", "/account"),
]
