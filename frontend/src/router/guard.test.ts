import { describe, it, expect, beforeEach, afterEach, vi } from 'vitest';
import { setActivePinia, createPinia } from 'pinia';
import axios from 'axios';
import { authGuard } from '@/router';
import { useAuthStore } from '@/store/authStore';

// 回归目标（评审 #2 的真因）：
// 刷新页面时内存 accessToken 必为空，但 HttpOnly Cookie cl_rt 仍有效。
// 守卫若「同步」判断 !accessToken，就会抢在 /auth/refresh 完成前把已登录用户弹回登录页
// —— 这正是线上表现「刷新一下就要重新登录」的根因。

const OK_BODY = {
  code: 200,
  success: true,
  msg: 'ok',
  data: {
    accessToken: 'fresh-token',
    userProfile: { id: 1, userName: 'partner_a', nickname: '小A' },
  },
};

let postSpy: ReturnType<typeof vi.spyOn>;

beforeEach(() => {
  setActivePinia(createPinia());
  postSpy = vi.spyOn(axios, 'post').mockRejectedValue(new Error('unexpected network call'));
});

afterEach(() => {
  vi.restoreAllMocks();
});

describe('路由鉴权守卫', () => {
  it('刷新后 Cookie 仍有效：守卫等待续期完成后放行，不弹回登录页', async () => {
    postSpy.mockResolvedValueOnce({ data: OK_BODY } as never);

    const result = await authGuard({ path: '/home', meta: { requiresAuth: true } });

    expect(result).toBeUndefined(); // undefined = 放行
  });

  it('续期被拒绝（Cookie 失效）：重定向到 /login', async () => {
    postSpy.mockRejectedValueOnce(
      Object.assign(new Error('unauthorized'), { response: { status: 401 } }),
    );

    const result = await authGuard({ path: '/home', meta: { requiresAuth: true } });

    expect(result).toBe('/login');
  });

  it('未登录访问 /login：探测一次会话后停在登录页（不重定向）', async () => {
    postSpy.mockRejectedValueOnce(
      Object.assign(new Error('unauthorized'), { response: { status: 401 } }),
    );

    const result = await authGuard({ path: '/login', meta: { public: true } });

    expect(result).toBeUndefined(); // 停在登录页
    expect(postSpy).toHaveBeenCalledTimes(1); // 必要的一次探测，且仅一次
  });

  it('已登录时访问 /login 重定向回 /home', async () => {
    useAuthStore().setAccessToken('existing-token');

    const result = await authGuard({ path: '/login', meta: { public: true } });

    expect(result).toBe('/home');
    expect(postSpy).not.toHaveBeenCalled(); // 已有令牌 → 短路
  });

  it('已登录但冷启动落在 /login（内存令牌为空、Cookie 有效）：恢复会话后自动进应用', async () => {
    postSpy.mockResolvedValueOnce({ data: OK_BODY } as never);

    const result = await authGuard({ path: '/login', meta: { public: true } });

    expect(result).toBe('/home');
  });

  it('守卫与请求层并发触发会话重建时，只打一次刷新接口', async () => {
    postSpy.mockResolvedValue({ data: OK_BODY } as never);
    const auth = useAuthStore();

    // 真实刷新页面时，守卫的 await 与页面组件的请求几乎同时发生
    const [guardResult] = await Promise.all([
      authGuard({ path: '/home', meta: { requiresAuth: true } }),
      auth.ensureSession(),
      auth.ensureSession(),
    ]);

    expect(guardResult).toBeUndefined();
    expect(postSpy).toHaveBeenCalledTimes(1);
  });

  it('同一次导航内多个子路由判定共用一次续期（守卫不会重复打接口）', async () => {
    postSpy.mockResolvedValue({ data: OK_BODY } as never);

    // 模拟连续导航（如根路径重定向后再进子页）
    const a = await authGuard({ path: '/home', meta: { requiresAuth: true } });
    const b = await authGuard({ path: '/timeline', meta: { requiresAuth: true } });

    expect([a, b]).toEqual([undefined, undefined]);
    expect(postSpy).toHaveBeenCalledTimes(1);
  });

  /**
   * 反证：把旧实现（同步判断）放到完全相同的输入与后端响应下，它会误判。
   * 这条用例的作用是证明上面的断言「确实在测这个竞态」，
   * 而不是在测一个本来就永远成立的恒等式。
   */
  it('反证：旧版同步守卫在相同场景下会把已登录用户误踢回登录页', async () => {
    postSpy.mockResolvedValueOnce({ data: OK_BODY } as never);

    // 旧实现：不 await，直接看内存令牌
    const legacyGuard = (to: { path: string; meta: Record<string, unknown> }) => {
      const auth = useAuthStore();
      if (to.meta.requiresAuth && !auth.accessToken) return '/login';
    };

    // 同一场景：Cookie 有效，只是内存令牌还没续上
    expect(legacyGuard({ path: '/home', meta: { requiresAuth: true } })).toBe('/login');

    // 新实现（同一场景）：等待续期，放行
    expect(await authGuard({ path: '/home', meta: { requiresAuth: true } })).toBeUndefined();
  });
});
