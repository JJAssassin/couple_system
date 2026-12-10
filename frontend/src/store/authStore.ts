import { defineStore } from 'pinia';
import { ref } from 'vue';
import axios from 'axios';
import api from '@/utils/request';
import { getApiBase } from '@/config/server';
import { clearOfflineScope } from '@/offline/queue';
import type { ApiResult, LoginResp, UserProfile } from '@/types';

// 安全说明（评审 #2）：
// - accessToken 仅存于内存（ref），不落 localStorage/sessionStorage/cookie，降低 XSS 持久化窃取面；
//   内存令牌仅在页面存活期内有效，刷新页面后由 /auth/refresh（HttpOnly Cookie cl_rt 自动携带）重建。
// - refreshToken 完全由后端写入 HttpOnly Cookie cl_rt，前端 JS 不可读、不可写，杜绝 XSS 窃取长生命周期凭据。
// - 仅把非敏感的用户资料缓存到 localStorage，便于刷新后即时渲染头像/昵称，不触及任何令牌。
const LS_PROFILE = 'cl_profile';

function safeProfileGet(): UserProfile | null {
  try {
    const v = localStorage.getItem(LS_PROFILE);
    return v ? (JSON.parse(v) as UserProfile) : null;
  } catch {
    return null;
  }
}
function safeProfileSet(p: UserProfile | null) {
  try {
    if (p) localStorage.setItem(LS_PROFILE, JSON.stringify(p));
    else localStorage.removeItem(LS_PROFILE);
  } catch {
    /* 忽略 */
  }
}

export const useAuthStore = defineStore('auth', () => {
  const accessToken = ref<string>('');
  const profile = ref<UserProfile | null>(safeProfileGet());
  // 401 级联时多个并发请求会同时触发退出：第一次真正打后端并清本地，
  // 其余直接复用同一个 promise，避免「退出接口 200 后又打出 8 个 401」的噪声。
  let signedOut = false;
  let logoutInFlight: Promise<void> | null = null;

  function setAccessToken(at: string) {
    accessToken.value = at;
    signedOut = false;
  }
  function setSession(at: string, p: UserProfile) {
    accessToken.value = at;
    profile.value = p;
    safeProfileSet(p);
    signedOut = false;
  }

  async function login(userName: string, password: string) {
    const { data } = await api.post('/auth/login', { userName, password });
    const r = (data as { data: LoginResp }).data;
    setSession(r.accessToken, r.userProfile);
  }

  async function logout() {
    if (logoutInFlight) return logoutInFlight;
    if (signedOut && !accessToken.value && !profile.value) return;
    logoutInFlight = (async () => {
      try {
        // 后端据 HttpOnly Cookie cl_rt 清除刷新令牌，前端无需传递任何令牌
        await api.post('/auth/logout');
      } catch {
        /* 忽略错误，强制本地登出 */
      }
      // 退出登录必须清掉当前账号的 IndexedDB 镜像与写队列，防止下一个账号读到上一个人的离线数据。
      await clearOfflineScope();
      accessToken.value = '';
      profile.value = null;
      safeProfileSet(null);
      signedOut = true;
    })();
    try {
      await logoutInFlight;
    } finally {
      logoutInFlight = null;
    }
  }

  /**
   * 静默续期：浏览器自动携带 HttpOnly Cookie cl_rt 调 /auth/refresh，
   * 后端轮换并返回新 accessToken（refresh 仍只在 Cookie 中，前端不接触）。
   * 注意：必须显式 withCredentials:true —— 本调用走原始 axios（非带凭据的 api 实例），
   * 否则 APK 跨站（WebView 源 https://localhost ↔ 后端不同源）时 cl_rt Cookie 不会被发送，
   * 导致刷新失败、App 冷启动后用户被静默登出（与 request.ts 的 doRefresh 保持一致）。
   */
  async function restoreSession() {
    const { data } = await axios.post(
      `${getApiBase()}/auth/refresh`,
      {},
      { withCredentials: true },
    );
    const r = (data as ApiResult<LoginResp>).data;
    setAccessToken(r.accessToken);
    if (r.userProfile) {
      profile.value = r.userProfile;
      safeProfileSet(r.userProfile);
    }
  }

  /**
   * 启动期「会话就绪」：可被路由守卫 await 的幂等入口。
   *
   * 为什么需要它（评审 #2 · 真因修复）：
   * refresh 后内存 accessToken 必为空（它从不落盘，这是有意的安全设计），而
   * HttpOnly Cookie cl_rt 仍然有效。若守卫「同步」判断 !accessToken，刷新页面
   * 时必然抢在续期完成之前判定为未登录 → 把已登录用户弹回登录页。
   *
   * 为什么必须是单例 promise：
   * 守卫每次导航都会调用，后端 /auth/refresh 有按 IP 的限流；不去重就会
   * 把桶打满（与 request.ts 里 REFRESH_COOLDOWN_MS 的顾虑同源）。
   * 失败后进入冷却期，避免「刷新页面 → 重试 → 又被限流」的放大循环。
   *
   * 2026-12 补充（临时失败 ≠ 会话失效）：
   * 原实现对**任何**失败都返回 false，而 `authGuard` 见 false 就 `return '/login'`。
   * 于是「后端限流 429」「网关 502」「弱网超时」这类**会话本身仍然有效**的临时故障，
   * 也会把合法用户踢回登录页 —— 与本函数存在的初衷直接矛盾。
   * 现在：429 / 5xx / 网络层错误先做有限次退避重试；只有「后端明确拒绝令牌」
   * （401/403/400）才立即判定为未就绪。
   */
  let sessionReady: Promise<boolean> | null = null;
  let sessionFailedAt = 0;
  const SESSION_RETRY_COOLDOWN_MS = 15_000;

  /**
   * 服务端明确表示「临时性」的故障：限流(429) / 服务端错误(5xx)。
   * 会话本身仍然有效，值得退避重试。
   *
   * 注意**不含**网络层失败（无 response）：断网时重试只会让用户对着空白页干等，
   * 且本项目已有 Service Worker 离线缓存兜底；保持原有的「直接判定未就绪」语义。
   */
  function isTransient(err: unknown): boolean {
    const status = (err as { response?: { status?: number } } | undefined)?.response?.status;
    return status === 429 || (status !== undefined && status >= 500);
  }

  const sleep = (ms: number) => new Promise<void>((r) => setTimeout(r, ms));

  async function restoreWithRetry(): Promise<boolean> {
    // 最多 3 次尝试（1 次 + 2 次退避重试）。退避 1.2s / 2.5s —— 足以越过限流窗口的抖动，
    // 又不会让用户对着登录页干等太久。
    const backoff = [1200, 2500];
    for (let attempt = 0; ; attempt++) {
      try {
        await restoreSession();
        return true;
      } catch (err) {
        if (!isTransient(err) || attempt >= backoff.length) throw err;
        await sleep(backoff[attempt]);
      }
    }
  }

  function ensureSession(): Promise<boolean> {
    // 已有内存令牌：无需任何网络往返
    if (accessToken.value) return Promise.resolve(true);
    // 冷却期内：直接判定为未就绪，不再打扰后端
    if (Date.now() - sessionFailedAt < SESSION_RETRY_COOLDOWN_MS) return Promise.resolve(false);
    if (sessionReady) return sessionReady;
    sessionReady = restoreWithRetry()
      .then(() => true)
      .catch(() => {
        sessionFailedAt = Date.now();
        return false;
      })
      .finally(() => {
        // 失败则释放单例，允许冷却期结束后重试；
        // 成功时 accessToken 已就位，后续调用走上面的短路分支，无需释放。
        if (!accessToken.value) sessionReady = null;
      });
    return sessionReady;
  }

  return {
    accessToken,
    profile,
    setAccessToken,
    setSession,
    login,
    logout,
    restoreSession,
    ensureSession,
  };
});
