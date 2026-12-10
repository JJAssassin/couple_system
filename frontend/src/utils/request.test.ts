import { describe, it, expect, beforeEach, vi } from 'vitest';
import { setActivePinia, createPinia } from 'pinia';
import axios, { AxiosError } from 'axios';
import api from '@/utils/request';
import { useAuthStore } from '@/store/authStore';
import { useNotifyStore, bindNotify } from '@/store/notifyStore';

// 用内存 adapter 模拟不同响应，验证 request 拦截器的三处分支：
// 1) 业务成功(success:true) -> 原样 resolve；2) 业务失败(success:false) -> reject；3) HTTP 403 -> reject。
function mockAdapter(body: unknown, status = 200) {
  api.defaults.adapter = (async (config: any) => ({
    data: body,
    status,
    statusText: status === 200 ? 'OK' : 'ERR',
    headers: {},
    config,
  })) as any;
}

beforeEach(() => {
  setActivePinia(createPinia());
  // node 环境无 localStorage，authStore 启动会读取；提供内存 shim
  const store: Record<string, string> = {};
  (globalThis as any).localStorage = {
    getItem: (k: string) => (k in store ? store[k] : null),
    setItem: (k: string, v: string) => { store[k] = v; },
    removeItem: (k: string) => { delete store[k]; },
  };
});

describe('request 拦截器', () => {
  it('业务成功时 resolve 并返回整体响应', async () => {
    mockAdapter({ code: 200, success: true, msg: 'ok', data: { hello: 'world' } });
    const res = await api.get('/test');
    expect((res.data as any).data.hello).toBe('world');
  });

  it('业务失败(success:false)时 reject', async () => {
    mockAdapter({ code: 400, success: false, msg: '参数错误', data: null });
    await expect(api.get('/test')).rejects.toBeTruthy();
  });

  it('HTTP 403 时 reject', async () => {
    mockAdapter({}, 403);
    await expect(api.get('/test')).rejects.toBeTruthy();
  });

  it('网络层错误弹出重试提示，点击重试重放原请求', async () => {
    useAuthStore().setAccessToken('fake-token');
    bindNotify(
      { success: vi.fn(), error: vi.fn(), info: vi.fn() } as any,
      { create: vi.fn(() => ({ destroy: vi.fn() })) } as any
    );
    let calls = 0;
    // 第一次抛网络错误（err.response 为 undefined），第二次（重放）成功
    api.defaults.adapter = (config: any) => {
      calls++;
      if (calls === 1) {
        const e = new AxiosError('network down', 'ECONNABORTED', config, {}, undefined);
        return Promise.reject(e);
      }
      return Promise.resolve({
        data: { success: true, data: 'ok' },
        status: 200,
        statusText: 'OK',
        headers: {},
        config,
      });
    };

    const reqErrSpy = vi.spyOn(useNotifyStore(), 'requestError');
    // 立即 catch，避免 rejected promise 在 await 间隙触发 unhandledRejection
    const p = api.get('/test').catch(() => {});
    await new Promise((r) => setTimeout(r, 20));

    expect(reqErrSpy).toHaveBeenCalledTimes(1);
    const onRetry = reqErrSpy.mock.calls[0][1];
    expect(typeof onRetry).toBe('function');

    // 模拟用户点「重试一下」按钮 → 重放原请求
    onRetry!();
    await new Promise((r) => setTimeout(r, 20));

    expect(calls).toBe(2);
    await p;
  });

  it('冷启动时会话就绪与 401 重试共享同一次刷新（修前会打两次）', async () => {
    // 真实场景：刷新/冷启动时内存令牌为空，两条路径几乎同时开始恢复会话——
    //   路径 1：AppRoot / 路由守卫调用 ensureSession()
    //   路径 2：页面组件的请求撞 401，走请求层的刷新分支
    // 修前两者各自持锁（store 的 restoreSession vs request.ts 的 refreshing），
    // 会各打一次 /auth/refresh，白耗后端「1 分钟 5 次」配额——配额被打满会让
    // 正常刷新页面也 429，进而被误判为未登录。
    let posts = 0;
    // 用手动闸门控制续期完成时机，精确复现真实时序：
    // 组件请求先发出（此时内存令牌为空，未带 Authorization）→ 续期随后才完成。
    // 若像 Promise.all 那样让续期先完成，请求会带上令牌，就测不到这个竞态了。
    let releaseRefresh!: (v: unknown) => void;
    const refreshGate = new Promise((r) => { releaseRefresh = r; });
    const postSpy = vi.spyOn(axios, 'post').mockImplementation(async () => {
      posts++;
      return refreshGate as never;
    });

    // 组件请求在令牌就位前发出 → 401
    api.defaults.adapter = ((config: any) => Promise.reject(new AxiosError(
      'Unauthorized', 'ERR_BAD_REQUEST', config, {},
      {
        data: { success: false, msg: 'unauthorized' },
        status: 401, statusText: 'Unauthorized', headers: {}, config,
      } as any,
    ))) as any;

    const auth = useAuthStore();
    const ready = auth.ensureSession();                 // 路径 1：守卫 / AppRoot 启动续期
    const call = api.get('/some/data').catch(() => {}); // 路径 2：请求先发出（无令牌）
    await new Promise((r) => setTimeout(r, 20));        // 先让 401 到达错误拦截器
    releaseRefresh({
      data: {
        code: 200, success: true, msg: 'ok',
        data: { accessToken: 'fresh-token', userProfile: { id: 1, userName: 'u' } },
      },
    });

    await Promise.all([ready, call]);

    expect(posts).toBe(1); // 修前 = 2（两条路径各自刷新一次）
    expect(auth.accessToken).toBe('fresh-token');
    postSpy.mockRestore();
  });

  it('401 刷新失败：错误文案中文化，且并发 401 只提示/登出一次', async () => {
    const auth = useAuthStore();
    auth.setAccessToken('expired-token');
    const errSpy = vi.spyOn(useNotifyStore(), 'error');
    const logoutSpy = vi.spyOn(auth, 'logout');
    vi.spyOn(axios, 'post').mockRejectedValueOnce(
      Object.assign(new Error('unauthorized'), { response: { status: 401 } }),
    );
    api.defaults.adapter = ((config: any) => Promise.reject(new AxiosError(
      'Request failed with status code 401', 'ERR_BAD_REQUEST', config, {},
      {
        data: { success: false }, status: 401, statusText: 'Unauthorized', headers: {}, config,
      } as any,
    ))) as any;

    // 两个并发请求共享同一次刷新；刷新失败后两路都会走到 401 兜底分支
    const results = await Promise.all([
      api.get('/a').catch((e) => e),
      api.get('/b').catch((e) => e),
    ]);

    expect(results).toHaveLength(2);
    for (const r of results) {
      expect((r as Error).message).toBe('登录已过期，请重新登录');
    }
    expect(errSpy).toHaveBeenCalledWith('登录已过期，请重新登录');
    expect(errSpy).toHaveBeenCalledTimes(1);
    expect(logoutSpy).toHaveBeenCalledTimes(1);
  });
});
