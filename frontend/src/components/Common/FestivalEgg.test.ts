import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { mount, flushPromises } from '@vue/test-utils';
import { setActivePinia, createPinia } from 'pinia';

// 回归：FestivalEgg 曾读 localStorage('cl_at') 判断登录态，而 accessToken 早已改为
// 仅内存存储、无任何写入方 → 组件静默失效。修复后必须跟随 authStore.accessToken，
// 且只在会话就绪（有 token）时才打接口；未登录时零请求、无 401 噪声。

const { listAnniversaries } = vi.hoisted(() => ({
  listAnniversaries: vi.fn().mockResolvedValue({ items: [], total: 0 }),
}));
vi.mock('@/api/anniversary', () => ({ listAnniversaries }));

vi.mock('@/composables/useDialogA11y', () => ({
  useDialogA11y: () => ({ dialogAttrs: {} }),
}));

import FestivalEgg from '@/components/Common/FestivalEgg.vue';
import { useAuthStore } from '@/store/authStore';

beforeEach(() => {
  setActivePinia(createPinia());
  listAnniversaries.mockClear();
  localStorage.clear();
});

afterEach(() => {
  vi.restoreAllMocks();
});

describe('FestivalEgg · 会话就绪判断', () => {
  it('未登录（无 accessToken）不打接口——登录页零 401 噪声', async () => {
    mount(FestivalEgg);
    await flushPromises();
    expect(listAnniversaries).not.toHaveBeenCalled();
  });

  it('accessToken 就绪后触发检查（覆盖刷新后续期回来场景）', async () => {
    const w = mount(FestivalEgg);
    const auth = useAuthStore();
    auth.setAccessToken('mem-token');
    await flushPromises();
    expect(listAnniversaries).toHaveBeenCalledTimes(1);
    w.unmount();
  });

  it('不依赖 localStorage cl_at：即便写入旧键也不额外触发', async () => {
    localStorage.setItem('cl_at', 'stale.jwt.token');
    const w = mount(FestivalEgg);
    await flushPromises();
    expect(listAnniversaries).not.toHaveBeenCalled();
    w.unmount();
  });
});
