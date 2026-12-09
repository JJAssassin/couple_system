import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { mount } from '@vue/test-utils';
import { setActivePinia, createPinia } from 'pinia';

// 回归：PartnerActivityToast 曾从 localStorage('cl_at') 解 JWT 取当前用户 Id，
// 但 accessToken 早已改为仅内存存储、无写入方 → currentUserId() 恒 null、提示全失效。
// 修复后必须取 authStore.profile.id，且只提示伴侣（senderId ≠ 自己）的改动。

type SyncCb = (sig: { senderId?: number | null; module: string; changes?: { kind: string }[] }) => void;
let syncCb: SyncCb = () => {};
const notify = vi.fn();

vi.mock('@/composables/useRealtime', () => ({
  useRealtime: () => ({ onAnySync: (cb: SyncCb) => { syncCb = cb; } }),
}));
vi.mock('@/store/notifyStore', () => ({
  useNotifyStore: () => ({ notify }),
}));

import PartnerActivityToast from '@/components/Common/PartnerActivityToast.vue';
import { useAuthStore } from '@/store/authStore';

beforeEach(() => {
  setActivePinia(createPinia());
  notify.mockClear();
  syncCb = () => {};
  localStorage.clear();
});

afterEach(() => {
  vi.restoreAllMocks();
});

describe('PartnerActivityToast · 当前用户身份识别', () => {
  it('伴侣（senderId ≠ profile.id）改动会弹轻提示', () => {
    const auth = useAuthStore();
    auth.setSession('mem-token', {
      id: 1, userName: 'partner_a', nickname: '小A',
    } as never);
    mount(PartnerActivityToast);

    syncCb({ senderId: 2, module: 'diary', changes: [{ kind: 'created' }] });
    expect(notify).toHaveBeenCalledTimes(1);
  });

  it('自己的改动（senderId === profile.id）不提示', () => {
    const auth = useAuthStore();
    auth.setSession('mem-token', {
      id: 1, userName: 'partner_a', nickname: '小A',
    } as never);
    mount(PartnerActivityToast);

    syncCb({ senderId: 1, module: 'diary', changes: [{ kind: 'created' }] });
    expect(notify).not.toHaveBeenCalled();
  });

  it('profile 未加载（无 id）时不提示，不会误把伴侣当自己', () => {
    mount(PartnerActivityToast);
    syncCb({ senderId: 2, module: 'wish', changes: [{ kind: 'created' }] });
    expect(notify).not.toHaveBeenCalled();
  });
});
