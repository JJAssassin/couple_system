import { describe, it, expect, beforeEach, afterEach, vi } from 'vitest';
import { setActivePinia, createPinia } from 'pinia';
import axios from 'axios';
import api from '@/utils/request';
import { useAuthStore } from '@/store/authStore';

// ensureSession 是「刷新页面不把已登录用户踢回登录页」的关键入口，
// 这里锁死四件事：① 能续期；② 并发只打一次（后端 /auth/refresh 有 5 次/分/IP 限流）；
// ③ 有令牌时短路；④ 失败后进入冷却，避免「重试→限流」放大循环。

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
  // 默认实现设为「抛错」：任何未被用例显式打桩的调用都会暴露出来，
  // 而不是悄悄发真实网络请求。
  postSpy = vi.spyOn(axios, 'post').mockRejectedValue(new Error('unexpected network call'));
});

afterEach(() => {
  vi.restoreAllMocks();
});

describe('authStore.ensureSession', () => {
  it('无令牌时静默续期：返回 true，且令牌与资料就位', async () => {
    postSpy.mockResolvedValueOnce({ data: OK_BODY } as never);
    const auth = useAuthStore();
    expect(auth.accessToken).toBe(''); // 前提：模拟刷新后内存令牌为空

    await expect(auth.ensureSession()).resolves.toBe(true);

    expect(auth.accessToken).toBe('fresh-token');
    expect(auth.profile?.userName).toBe('partner_a');
    expect(postSpy).toHaveBeenCalledTimes(1);
  });

  it('续期请求必须带 withCredentials（APK 跨站时 cl_rt Cookie 才会被发送）', async () => {
    postSpy.mockResolvedValueOnce({ data: OK_BODY } as never);
    await useAuthStore().ensureSession();

    const cfg = postSpy.mock.calls[0][2] as { withCredentials?: boolean };
    expect(cfg?.withCredentials).toBe(true);
  });

  it('并发调用只打一次刷新接口（守卫每次导航都会调用，不能把限流桶打满）', async () => {
    postSpy.mockResolvedValue({ data: OK_BODY } as never);
    const auth = useAuthStore();

    const results = await Promise.all([
      auth.ensureSession(),
      auth.ensureSession(),
      auth.ensureSession(),
    ]);

    expect(results).toEqual([true, true, true]);
    expect(postSpy).toHaveBeenCalledTimes(1);
  });

  it('已有内存令牌时短路，零网络请求', async () => {
    const auth = useAuthStore();
    auth.setAccessToken('existing-token');

    await expect(auth.ensureSession()).resolves.toBe(true);

    expect(postSpy).not.toHaveBeenCalled();
    expect(auth.accessToken).toBe('existing-token');
  });

  it('续期被明确拒绝（401）时返回 false，且不抛出未处理拒绝', async () => {
    postSpy.mockRejectedValueOnce(
      Object.assign(new Error('unauthorized'), { response: { status: 401 } }),
    );
    const auth = useAuthStore();

    await expect(auth.ensureSession()).resolves.toBe(false);

    expect(auth.accessToken).toBe('');
  });

  it('失败后进入冷却期：冷却内不再重试，冷却外允许重试', async () => {
    const nowSpy = vi.spyOn(Date, 'now');
    nowSpy.mockReturnValue(1_000_000);

    postSpy.mockRejectedValueOnce(new Error('network down'));
    const auth = useAuthStore();

    await expect(auth.ensureSession()).resolves.toBe(false);
    expect(postSpy).toHaveBeenCalledTimes(1);

    // 冷却期内（5s < 15s）：直接判定未就绪，不打接口
    nowSpy.mockReturnValue(1_000_000 + 5_000);
    await expect(auth.ensureSession()).resolves.toBe(false);
    expect(postSpy).toHaveBeenCalledTimes(1);

    // 冷却期外（16s > 15s）：允许重试，网络恢复后能自愈
    nowSpy.mockReturnValue(1_000_000 + 16_000);
    postSpy.mockResolvedValueOnce({ data: OK_BODY } as never);
    await expect(auth.ensureSession()).resolves.toBe(true);
    expect(postSpy).toHaveBeenCalledTimes(2);
  });

  /**
   * 2026-12 新增：临时失败 ≠ 会话失效。
   *
   * 背景：`authGuard` 见 `ensureSession()` 返回 false 就 `return '/login'`。
   * 原实现对**任何**失败都返回 false，于是后端限流(429) / 服务端错误(5xx) 这类
   * 「会话其实仍然有效」的临时故障也会把合法用户踢回登录页 —— 与 ensureSession
   * 存在的初衷（刷新页面不踢人）直接矛盾。实测复现：连续整页重载触发 429 后丢失会话。
   */
  describe('临时性失败（429 / 5xx）退避重试', () => {
    beforeEach(() => {
      vi.useFakeTimers();
    });
    afterEach(() => {
      vi.useRealTimers();
    });

    it('429 限流后退避重试，重试成功则会话恢复（不踢回登录页）', async () => {
      postSpy
        .mockRejectedValueOnce(
          Object.assign(new Error('too many requests'), { response: { status: 429 } }),
        )
        .mockResolvedValueOnce({ data: OK_BODY } as never);

      const auth = useAuthStore();
      const p = auth.ensureSession();
      // 推进退避定时器（1.2s）
      await vi.advanceTimersByTimeAsync(1300);

      await expect(p).resolves.toBe(true);
      expect(auth.accessToken).toBe('fresh-token');
      expect(postSpy).toHaveBeenCalledTimes(2);
    });

    it('5xx 服务端错误同样重试', async () => {
      postSpy
        .mockRejectedValueOnce(Object.assign(new Error('bad gateway'), { response: { status: 502 } }))
        .mockResolvedValueOnce({ data: OK_BODY } as never);

      const p = useAuthStore().ensureSession();
      await vi.advanceTimersByTimeAsync(1300);

      await expect(p).resolves.toBe(true);
      expect(postSpy).toHaveBeenCalledTimes(2);
    });

    it('重试次数有上限：连续 429 最终仍返回 false，不会无限打接口', async () => {
      postSpy.mockRejectedValue(
        Object.assign(new Error('too many requests'), { response: { status: 429 } }),
      );

      const p = useAuthStore().ensureSession();
      await vi.advanceTimersByTimeAsync(10_000);

      await expect(p).resolves.toBe(false);
      // 1 次首试 + 2 次退避重试 = 3 次，不多不少
      expect(postSpy).toHaveBeenCalledTimes(3);
    });

    it('401（令牌确实失效）不重试：立即判定未就绪', async () => {
      postSpy.mockRejectedValue(
        Object.assign(new Error('unauthorized'), { response: { status: 401 } }),
      );

      const p = useAuthStore().ensureSession();
      await vi.advanceTimersByTimeAsync(10_000);

      await expect(p).resolves.toBe(false);
      expect(postSpy).toHaveBeenCalledTimes(1);
    });
  });
});

describe('authStore.logout 幂等', () => {
  it('并发退出只打一次后端接口，之后重复调用不再打（避免 401 级联）', async () => {
    const postApiSpy = vi.spyOn(api, 'post').mockResolvedValue({ data: { success: true } } as never);
    const auth = useAuthStore();
    auth.setAccessToken('expired-token');

    await Promise.all([auth.logout(), auth.logout(), auth.logout()]);
    expect(postApiSpy).toHaveBeenCalledTimes(1);
    expect(auth.accessToken).toBe('');
    expect(auth.profile).toBeNull();

    await auth.logout();
    expect(postApiSpy).toHaveBeenCalledTimes(1);
  });
});
